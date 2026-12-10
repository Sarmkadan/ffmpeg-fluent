using System;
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
}
