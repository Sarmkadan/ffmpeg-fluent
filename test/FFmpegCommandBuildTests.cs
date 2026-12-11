#nullable enable

using System;
using Xunit;

namespace FFmpegFluent.Tests;

/// <summary>
/// Tests for <see cref="FFmpegCommand.BuildCommandLine"/> argument ordering and <see cref="FFmpegCommand.WithVideo"/> placement.
/// </summary>
public class FFmpegCommandBuildTests
{
    [Fact]
    public void BuildCommandLine_OrdersGlobalOptionsInputsFilterGraphThenOutputs()
    {
        var command = CreateCommand()
            .GlobalOption("y")
            .AddInput("in.mp4")
            .WithFilterGraph(g => g.AddFilter("scale=1280:720"))
            .AddOutput("out.mp4");

        Assert.Equal(@"-y -i in.mp4 -filter_complex ""scale=1280\:720"" out.mp4", command.BuildCommandLine());
    }

    [Fact]
    public void BuildCommandLine_MultipleInputsAndOutputs_KeepInsertionOrder()
    {
        var command = CreateCommand()
            .AddInput("a.mp4")
            .AddInput("b.mp4")
            .AddOutput("x.mp4")
            .AddOutput("y.mp4");

        Assert.Equal("-i a.mp4 -i b.mp4 x.mp4 y.mp4", command.BuildCommandLine());
    }

    [Fact]
    public void GlobalOption_WithoutValue_EmitsFlagOnly()
    {
        var command = CreateCommand()
            .GlobalOption("y")
            .AddInput("in.mp4")
            .AddOutput("out.mp4");

        Assert.Equal("-y -i in.mp4 out.mp4", command.BuildCommandLine());
    }

    [Fact]
    public void GlobalOption_WithValue_EmitsKeyAndValue()
    {
        var command = CreateCommand()
            .GlobalOption("loglevel", "error")
            .AddInput("in.mp4")
            .AddOutput("out.mp4");

        Assert.Equal("-loglevel error -i in.mp4 out.mp4", command.BuildCommandLine());
    }

    [Fact]
    public void WithVideo_BeforeAnyOutput_AppliesToNextOutputOnly()
    {
        var command = CreateCommand()
            .AddInput("in.mp4")
            .WithVideo(v => v.Codec("libx264"))
            .AddOutput("a.mp4")
            .AddOutput("b.mp4");

        Assert.Equal("-i in.mp4 -c:v libx264 a.mp4 b.mp4", command.BuildCommandLine());
    }

    [Fact]
    public void WithVideo_AfterOutputs_AppliesToLastOutputOnly()
    {
        var command = CreateCommand()
            .AddInput("in.mp4")
            .AddOutput("a.mp4")
            .AddOutput("b.mp4")
            .WithVideo(v => v.Codec("libx264"));

        Assert.Equal("-i in.mp4 a.mp4 -c:v libx264 b.mp4", command.BuildCommandLine());
    }

    [Fact]
    public void WithFilterGraph_EmptyGraph_EmitsNoFilterComplex()
    {
        var command = CreateCommand()
            .AddInput("in.mp4")
            .WithFilterGraph(_ => { })
            .AddOutput("out.mp4");

        Assert.Equal("-i in.mp4 out.mp4", command.BuildCommandLine());
    }

    [Fact]
    public void WithFilterGraph_ColonAndQuotes_AreEscapedByEscapeFilterGraph()
    {
        var command = CreateCommand()
            .AddInput("in.mp4")
            .WithFilterGraph(g => g.AddFilter("drawtext=text='a':x=\"b\""))
            .AddOutput("out.mp4");

        Assert.Equal(@"-i in.mp4 -filter_complex ""drawtext=text='\''a'\''\:x=\""b\"""" out.mp4", command.BuildCommandLine());
    }

    [Fact]
    public void PreviewArguments_EqualsBuildCommandLine()
    {
        var command = CreateCommand()
            .GlobalOption("y")
            .AddInput("in.mp4")
            .WithFilterGraph(g => g.AddFilter("scale=640:360"))
            .AddOutput("out.mp4", o => o.Format("mp4"))
            .WithVideo(v => v.Crf(23));

        Assert.Equal(command.BuildCommandLine(), command.PreviewArguments());
    }

    [Fact]
    public void ApplyPreset_Null_ThrowsArgumentNullException()
    {
        var command = CreateCommand();

        Assert.Throws<ArgumentNullException>(() => command.ApplyPreset(null!));
    }

    private static FFmpegCommand CreateCommand() => FFmpegCommand.Create(new StubLocator());

    private sealed class StubLocator : IFFmpegLocator
    {
        public string FFmpegPath => "ffmpeg";

        public string FFprobePath => "ffprobe";

        public FFmpegVersion Version => new(6, 0, 0);

        public FFmpegVersion FFprobeVersion => new(6, 0, 0);

        public FFmpegCommand CreateCommand() => FFmpegCommand.Create(this);
    }
}
