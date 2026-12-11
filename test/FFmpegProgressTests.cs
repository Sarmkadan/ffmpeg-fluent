using System;
using System.Globalization;
using Xunit;

namespace FFmpegFluent.Tests;

/// <summary>
/// Tests for <see cref="FFmpegProgress"/> parsing of stderr and <c>-progress</c> lines.
/// </summary>
public class FFmpegProgressTests
{
    [Theory]
    [InlineData("out_time_ms=5000000")]
    [InlineData("out_time_us=5000000")]
    [InlineData("out_time=00:00:05.000000")]
    [InlineData("frame=1 fps=25 time=00:00:05.00 bitrate=1k")]
    public void ParsesProcessedTimeFromProgressKeys(string line)
    {
        Assert.True(FFmpegProgress.TryParse(line, out var progress));
        Assert.Equal(TimeSpan.FromSeconds(5), progress!.ProcessedTime);
    }

    [Fact]
    public void OutTimeMsIsTreatedAsMicroseconds()
    {
        Assert.True(FFmpegProgress.TryParse("out_time_ms=1500000", out var progress));
        Assert.Equal(TimeSpan.FromSeconds(1.5), progress!.ProcessedTime);
    }

    [Fact]
    public void OverflowingMicrosecondsAreIgnored()
    {
        Assert.False(FFmpegProgress.TryParse("out_time_us=99999999999999999999", out _));
    }

    [Fact]
    public void InPlaceMergeKeepsEarlierFieldsWhenLaterLineHasOnlySomeKeys()
    {
        var current = new FFmpegProgress();

        Assert.True(FFmpegProgress.TryParse("frame=100 fps=25.0 time=00:00:04.00", current));
        Assert.True(FFmpegProgress.TryParse("frame=200", current));

        Assert.Equal(200, current.FrameCount);
        Assert.Equal(25.0, current.Fps);
        Assert.Equal(TimeSpan.FromSeconds(4), current.ProcessedTime);
    }

    [Fact]
    public void InPlaceMergeUpdatesTheSameInstance()
    {
        var current = new FFmpegProgress();

        Assert.True(FFmpegProgress.TryParse("speed=2.5x", current));

        Assert.Equal(2.5, current.SpeedX);
    }

    [Fact]
    public void InPlaceMergeWithNullCurrentReturnsFalse()
    {
        Assert.False(FFmpegProgress.TryParse("frame=1", null!));
    }

    [Fact]
    public void InPlaceMergeWithBlankLineLeavesCurrentUnchanged()
    {
        var current = new FFmpegProgress { FrameCount = 7 };

        Assert.False(FFmpegProgress.TryParse("   ", current));
        Assert.Equal(7, current.FrameCount);
    }

    private const string StatsLine = "frame= 1234 fps= 29.97 q=28.0 size=   10240kB time=00:01:23.45 bitrate=1004.6kbits/s speed=1.25x";

    [Fact]
    public void StatsLineParsesEveryField()
    {
        Assert.True(FFmpegProgress.TryParse(StatsLine, out var progress, out var rawLine));

        Assert.Equal(StatsLine, rawLine);
        Assert.Equal(1234L, progress!.FrameCount);
        Assert.Equal(29.97, progress.Fps);
        Assert.Equal(TimeSpan.FromMilliseconds(83450), progress.ProcessedTime);
        Assert.Equal("1004.6kbits/s", progress.Bitrate);
        Assert.Equal(1.25, progress.SpeedX);
        Assert.Null(progress.Percent);
    }

    [Fact]
    public void StatsLineParsesIdenticallyUnderGermanCulture()
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");
        try
        {
            Assert.True(FFmpegProgress.TryParse(StatsLine, out var progress));

            Assert.Equal(29.97, progress!.Fps);
            Assert.Equal(TimeSpan.FromMilliseconds(83450), progress.ProcessedTime);
            Assert.Equal(1.25, progress.SpeedX);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData("time=00:00:01.123", 1123)]
    [InlineData("time=00:00:01.500", 1500)]
    [InlineData("time=00:00:01.999", 1999)]
    [InlineData("time=00:00:01.05", 1050)]
    [InlineData("time=01:02:03.45", 3723450)]
    public void TimeFractionIsScaledByDigitCount(string line, int expectedMilliseconds)
    {
        Assert.True(FFmpegProgress.TryParse(line, out var progress));

        Assert.Equal(TimeSpan.FromMilliseconds(expectedMilliseconds), progress!.ProcessedTime);
    }

    [Fact]
    public void BitrateNotAvailableMapsToNull()
    {
        Assert.True(FFmpegProgress.TryParse("frame=10 bitrate=N/A", out var progress));

        Assert.Null(progress!.Bitrate);
        Assert.Equal(10L, progress.FrameCount);
    }

    [Fact]
    public void SpeedNotAvailableLeavesSpeedNull()
    {
        Assert.True(FFmpegProgress.TryParse("frame=10 speed=N/A", out var progress));

        Assert.Null(progress!.SpeedX);
        Assert.Equal(10L, progress.FrameCount);
    }

    [Theory]
    [InlineData("frame=5 fps=-1")]
    [InlineData("frame=5 fps=nan")]
    public void InvalidFpsMapsToNullButLineStillCounts(string line)
    {
        Assert.True(FFmpegProgress.TryParse(line, out var progress));

        Assert.Null(progress!.Fps);
        Assert.Equal(5L, progress.FrameCount);
    }

    [Fact]
    public void NegativeFrameCountMapsToNullButLineStillCounts()
    {
        Assert.True(FFmpegProgress.TryParse("frame=-1 time=00:00:01.00", out var progress));

        Assert.Null(progress!.FrameCount);
        Assert.Equal(TimeSpan.FromSeconds(1), progress.ProcessedTime);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t")]
    public void NullOrWhitespaceLineReturnsFalseWithNoRawLine(string? line)
    {
        Assert.False(FFmpegProgress.TryParse(line, out var progress, out var rawLine));

        Assert.Null(progress);
        Assert.Null(rawLine);
    }

    [Theory]
    [InlineData("Stream #0:0: Video: h264 (High), yuv420p, 1920x1080")]
    [InlineData("Duration: 00:01:23.45, start: 0.000000, bitrate: 1004 kb/s")]
    public void UnrelatedLogLineReturnsFalse(string line)
    {
        Assert.False(FFmpegProgress.TryParse(line, out var progress));

        Assert.Null(progress);
    }
}
