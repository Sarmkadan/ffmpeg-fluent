#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Xunit;

namespace FFmpegFluent.Tests;

/// <summary>
/// Tests for <see cref="FFmpegProgress.Percent"/> computed from <see cref="FFmpegCommand.WithExpectedDuration"/>.
/// </summary>
public class FFmpegCommandPercentTests
{
    [Theory]
    [InlineData(0, 10, 0.0)]
    [InlineData(2.5, 10, 25.0)]
    [InlineData(10, 10, 100.0)]
    [InlineData(15, 10, 100.0)]
    public void ComputePercentIsProcessedOverTotalClampedToRange(double processedSeconds, double totalSeconds, double expected)
    {
        var percent = FFmpegCommand.ComputePercent(TimeSpan.FromSeconds(processedSeconds), TimeSpan.FromSeconds(totalSeconds));

        Assert.Equal(expected, percent, precision: 9);
    }

    [Fact]
    public void WithPercentProgressSetsPercentOnEachReportBeforeForwarding()
    {
        var fake = new FakeProgress();
        var reporter = FFmpegCommand.WithPercentProgress(fake, TimeSpan.FromSeconds(4));

        reporter.Report(new FFmpegProgress { ProcessedTime = TimeSpan.FromSeconds(1) });
        reporter.Report(new FFmpegProgress { ProcessedTime = TimeSpan.FromSeconds(3) });

        Assert.Equal(new double?[] { 25.0, 75.0 }, fake.Received(p => p.Percent));
    }

    [Fact]
    public void WithPercentProgressClampsWhenProcessedTimeExceedsTotal()
    {
        var fake = new FakeProgress();
        var reporter = FFmpegCommand.WithPercentProgress(fake, TimeSpan.FromSeconds(4));

        reporter.Report(new FFmpegProgress { ProcessedTime = TimeSpan.FromSeconds(9) });

        Assert.Equal(new double?[] { 100.0 }, fake.Received(p => p.Percent));
    }

    [Fact]
    public void WithPercentActionSetsPercentBeforeInvokingCallback()
    {
        var received = new List<double?>();
        var action = FFmpegCommand.WithPercent(p => received.Add(p.Percent), TimeSpan.FromSeconds(8));

        action(new FFmpegProgress { ProcessedTime = TimeSpan.FromSeconds(2) });
        action(new FFmpegProgress { ProcessedTime = TimeSpan.FromSeconds(20) });

        Assert.Equal(new double?[] { 25.0, 100.0 }, received);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void WithExpectedDurationRejectsNonPositiveDuration(double seconds)
    {
        var command = FFmpegCommand.Create();

        Assert.Throws<ArgumentOutOfRangeException>(() => command.WithExpectedDuration(TimeSpan.FromSeconds(seconds)));
    }

    [Fact]
    public async Task RunAsyncReportsPercentAndReturnsExitCodeWhenExpectedDurationIsSet()
    {
        var fake = new FakeProgress();
        var outputPath = Path.Combine(Path.GetTempPath(), $"ffmpeg-fluent-percent-{Guid.NewGuid():N}.mp4");

        try
        {
            var exitCode = await CreateTestCommand(outputPath)
                .WithExpectedDuration(TimeSpan.FromSeconds(2))
                .RunAsync(fake);

            Assert.Equal(0, exitCode);
            Assert.NotEmpty(fake.Received(p => p.Percent));
            Assert.All(fake.Received(p => p.Percent), percent => Assert.InRange(percent!.Value, 0, 100));
        }
        finally
        {
            File.Delete(outputPath);
        }
    }

    [Fact]
    public async Task RunAsyncLeavesPercentNullWithoutExpectedDuration()
    {
        var fake = new FakeProgress();
        var outputPath = Path.Combine(Path.GetTempPath(), $"ffmpeg-fluent-percent-{Guid.NewGuid():N}.mp4");

        try
        {
            await CreateTestCommand(outputPath).RunAsync(fake);

            Assert.NotEmpty(fake.Received(p => p.ProcessedTime));
            Assert.All(fake.Received(p => p.Percent), percent => Assert.Null(percent));
        }
        finally
        {
            File.Delete(outputPath);
        }
    }

    private static FFmpegCommand CreateTestCommand(string outputPath)
    {
        return FFmpegCommand.Create()
            .GlobalOption("f", "lavfi")
            .AddInput("testsrc=duration=2:size=64x64:rate=10")
            .AddOutput(outputPath);
    }

    /// <summary>
    /// Records every reported value so tests can inspect what the wrapper forwarded.
    /// </summary>
    private sealed class FakeProgress : IProgress<FFmpegProgress>
    {
        private readonly List<FFmpegProgress> _reports = new();

        public void Report(FFmpegProgress value) => _reports.Add(value);

        public List<T> Received<T>(Func<FFmpegProgress, T> selector)
        {
            var result = new List<T>();
            foreach (var report in _reports)
            {
                result.Add(selector(report));
            }

            return result;
        }
    }
}
