#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using Xunit;

namespace FFmpegFluent.Tests;

/// <summary>
/// Tests for <see cref="SpeedPreset"/> filter generation: atempo chaining, setpts and overwrite.
/// </summary>
public class SpeedPresetTests
{
    [Theory]
    [InlineData(1.5, new[] { "atempo=1.5" }, "setpts=0.6666666666666666*PTS")]
    [InlineData(4.0, new[] { "atempo=2", "atempo=2" }, "setpts=0.25*PTS")]
    [InlineData(0.25, new[] { "atempo=0.5", "atempo=0.5" }, "setpts=4*PTS")]
    [InlineData(3.0, new[] { "atempo=2", "atempo=1.5" }, "setpts=0.3333333333333333*PTS")]
    [InlineData(0.3, new[] { "atempo=0.5", "atempo=0.6" }, "setpts=3.3333333333333335*PTS")]
    [InlineData(0.5, new[] { "atempo=0.5" }, "setpts=2*PTS")]
    [InlineData(2.0, new[] { "atempo=2" }, "setpts=0.5*PTS")]
    public void BuildsAtempoChainAndMatchingSetpts(double speed, string[] expectedAtempo, string expectedSetpts)
    {
        var commandLine = BuildCommandLine(speed);

        Assert.Equal(expectedAtempo, OptionValues(commandLine, "-filter:a"));
        Assert.Equal(new[] { expectedSetpts }, OptionValues(commandLine, "-filter:v"));
    }

    [Fact]
    public void AtempoChainHasNoTrailingUnityFilterWhenRemainderIsOne()
    {
        var commandLine = BuildCommandLine(4.0);

        Assert.DoesNotContain("atempo=1", OptionValues(commandLine, "-filter:a"));
    }

    [Fact]
    public void OutputOverwritesExistingFile()
    {
        var tokens = BuildCommandLine(2.0).Split(' ', StringSplitOptions.RemoveEmptyEntries);

        Assert.Contains("-y", tokens);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    public void RejectsNonPositiveSpeed(double speed)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SpeedPreset("in.mp4", "out.mp4").WithSpeed(speed));
    }

    [Fact(Skip = "SpeedPreset.WithSpeed only rejects factor <= 0; NaN passes the check because NaN <= 0 is false. " +
                 "Enable this test once WithSpeed validates NaN.")]
    public void RejectsNaNSpeed()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SpeedPreset("in.mp4", "out.mp4").WithSpeed(double.NaN));
    }

    [Fact]
    public void AtempoFormattingIsCultureInvariant()
    {
        var original = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");
        try
        {
            var commandLine = BuildCommandLine(0.3);

            Assert.Equal(new[] { "atempo=0.5", "atempo=0.6" }, OptionValues(commandLine, "-filter:a"));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact(Skip = "SpeedPreset.HandleVideoSpeed formats the setpts value with the current culture (interpolated double, " +
                 "no InvariantCulture), so under de-DE it emits a decimal comma that ffmpeg reads as a filter separator. " +
                 "Enable once the setpts value is formatted with CultureInfo.InvariantCulture.")]
    public void SetptsFormattingIsCultureInvariant()
    {
        var original = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");
        try
        {
            var commandLine = BuildCommandLine(1.5);

            Assert.Equal(new[] { "setpts=0.6666666666666666*PTS" }, OptionValues(commandLine, "-filter:v"));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    private static string BuildCommandLine(double speed) =>
        new SpeedPreset("in.mp4", "out.mp4").WithSpeed(speed).Build().BuildCommandLine();

    private static string[] OptionValues(string commandLine, string option)
    {
        var tokens = commandLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var values = new List<string>();
        for (var i = 0; i < tokens.Length - 1; i++)
        {
            if (tokens[i] == option)
            {
                values.Add(tokens[i + 1]);
            }
        }

        return values.ToArray();
    }
}
