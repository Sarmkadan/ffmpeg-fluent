#nullable enable

using System;
using System.IO;
using System.Linq;
using Xunit;

namespace FFmpegFluent.Tests;

/// <summary>
/// Tests for the two-pass argument strings produced by <see cref="FFmpegCommand.BuildPassArguments"/>.
/// </summary>
public class FFmpegCommandTwoPassTests
{
    private static string NullSink => OperatingSystem.IsWindows() ? "NUL" : "/dev/null";

    [Fact]
    public void BuildPassArguments_Pass1_EndsWithNullMuxerAndPlatformSink()
    {
        var args = CreateCommand("out.mp4").BuildPassArguments(1).ToArray();

        Assert.Equal(new[] { "-f", "null", NullSink }, args[^3..]);
    }

    [Fact]
    public void BuildPassArguments_Pass1_OmitsOutputPath()
    {
        var args = CreateCommand("out.mp4").BuildPassArguments(1).ToArray();

        Assert.DoesNotContain("out.mp4", args);
        Assert.Equal(1, args.Count(a => a == "-f"));
    }

    [Fact]
    public void BuildPassArguments_Pass1_SetsPassOneAndDisablesAudio()
    {
        var args = CreateCommand("out.mp4").BuildPassArguments(1).ToArray();

        var passIndex = Array.IndexOf(args, "-pass");
        Assert.True(passIndex >= 0);
        Assert.Equal("1", args[passIndex + 1]);
        Assert.Contains("-an", args);
    }

    [Fact]
    public void BuildPassArguments_Pass1_PassOptionsPrecedeNullMuxer()
    {
        var args = CreateCommand("out.mp4").BuildPassArguments(1).ToArray();

        var nullIndex = Array.IndexOf(args, "null");
        Assert.True(Array.IndexOf(args, "-pass") < nullIndex);
        Assert.True(Array.FindIndex(args, a => a.StartsWith("-passlogfile ", StringComparison.Ordinal)) < nullIndex);
    }

    [Fact]
    public void BuildPassArguments_Pass2_EndsWithOutputPathAndNoNullMuxer()
    {
        var args = CreateCommand("out.mp4").BuildPassArguments(2).ToArray();

        Assert.Equal("out.mp4", args[^1]);
        Assert.DoesNotContain("null", args);
        Assert.DoesNotContain(NullSink, args);
        Assert.Equal("2", args[Array.IndexOf(args, "-pass") + 1]);
    }

    [Fact]
    public void BuildPassArguments_Pass2_PassOptionsPrecedeOutputPath()
    {
        var args = CreateCommand("out.mp4").BuildPassArguments(2).ToArray();

        Assert.True(Array.FindIndex(args, a => a.StartsWith("-passlogfile ", StringComparison.Ordinal)) < args.Length - 1);
        Assert.True(Array.IndexOf(args, "-pass") < args.Length - 1);
    }

    [Fact]
    public void BuildPassArguments_Passes_ShareTheSameLogPrefix()
    {
        var command = CreateCommand("out.mp4", "logs/run1");

        var pass1 = command.BuildPassArguments(1).ToArray();
        var pass2 = command.BuildPassArguments(2).ToArray();

        var expected = $"-passlogfile {ArgumentEscaper.EscapePath("logs/run1")}";
        Assert.Contains(expected, pass1);
        Assert.Contains(expected, pass2);
    }

    [Fact]
    public void BuildPassArguments_PassLogFilePathWithSpaces_IsEscaped()
    {
        const string prefix = "my logs/pass prefix";
        var args = CreateCommand("out.mp4", prefix).BuildPassArguments(1).ToArray();

        var escaped = ArgumentEscaper.EscapePath(prefix);
        Assert.NotEqual(prefix, escaped);
        Assert.Contains($"-passlogfile {escaped}", args);
        Assert.DoesNotContain($"-passlogfile {prefix}", args);
    }

    [Fact]
    public void BuildPassArguments_KeepsInputAndVideoOptionsInBothPasses()
    {
        var command = FFmpegCommand.Create(new StubLocator())
            .AddInput("in.mp4")
            .WithVideo(v => v.Codec("libx264"))
            .AddOutput("out.mp4")
            .WithTwoPass("prefix");

        var pass1 = string.Join(" ", command.BuildPassArguments(1));
        var pass2 = string.Join(" ", command.BuildPassArguments(2));

        Assert.StartsWith("-i in.mp4 ", pass1, StringComparison.Ordinal);
        Assert.StartsWith("-i in.mp4 ", pass2, StringComparison.Ordinal);
        Assert.Contains("-c:v libx264", pass1);
        Assert.Contains("-c:v libx264", pass2);
    }

    [Fact]
    public void BuildPassArguments_WithoutWithTwoPass_Throws()
    {
        var command = FFmpegCommand.Create(new StubLocator())
            .AddInput("in.mp4")
            .AddOutput("out.mp4");

        Assert.Throws<InvalidOperationException>(() => command.BuildPassArguments(1).ToArray());
    }

    [Fact]
    public void BuildPassArguments_MultipleOutputs_Throws()
    {
        var command = CreateCommand("out.mp4").AddOutput("other.mp4");

        Assert.Throws<InvalidOperationException>(() => command.BuildPassArguments(1).ToArray());
    }

    [Fact]
    public void BuildPassArguments_InvalidPass_Throws()
    {
        var command = CreateCommand("out.mp4");

        Assert.Throws<ArgumentOutOfRangeException>(() => command.BuildPassArguments(3).ToArray());
    }

    [Fact]
    public void WithTwoPass_NullPath_GeneratesPrefixInTempDirectoryWithoutCreatingFile()
    {
        var command = FFmpegCommand.Create(new StubLocator())
            .AddInput("in.mp4")
            .AddOutput("out.mp4")
            .WithTwoPass();

        var passlog = command.BuildPassArguments(1).Single(a => a.StartsWith("-passlogfile ", StringComparison.Ordinal));
        var prefix = passlog.Substring("-passlogfile ".Length).Trim('"');

        Assert.StartsWith(Path.GetTempPath(), prefix, StringComparison.Ordinal);
        Assert.False(File.Exists(prefix));
    }

    private static FFmpegCommand CreateCommand(string output, string passLogPrefix = "prefix") =>
        FFmpegCommand.Create(new StubLocator())
            .AddInput("in.mp4")
            .AddOutput(output)
            .WithTwoPass(passLogPrefix);

    private sealed class StubLocator : IFFmpegLocator
    {
        public string FFmpegPath => "ffmpeg";

        public string FFprobePath => "ffprobe";

        public FFmpegVersion Version => new(6, 0, 0);

        public FFmpegVersion FFprobeVersion => new(6, 0, 0);

        public FFmpegCommand CreateCommand() => FFmpegCommand.Create(this);
    }
}
