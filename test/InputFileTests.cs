#nullable enable

using Xunit;

namespace FFmpegFluent.Tests;

/// <summary>
/// Tests for <see cref="InputFile"/> time formatting, option ordering and argument guards.
/// </summary>
public class InputFileTests
{
    [Fact]
    public void Seek_BeyondTwentyFourHours_KeepsTotalHours()
    {
        var input = new InputFile("input.mp4").Seek(new TimeSpan(25, 30, 0));

        Assert.Contains("-ss 25:30:00.000", input.BuildArgs());
    }

    [Fact]
    public void Duration_BeyondTwentyFourHours_KeepsTotalHours()
    {
        var input = new InputFile("input.mp4").Duration(TimeSpan.FromHours(25));

        Assert.Contains("-t 25:00:00.000", input.BuildArgs());
    }

    [Fact]
    public void Seek_SubSecondValue_FormatsMilliseconds()
    {
        var input = new InputFile("input.mp4").Seek(TimeSpan.FromMilliseconds(1500));

        Assert.Contains("-ss 00:00:01.500", input.BuildArgs());
    }

    [Fact]
    public void Duration_SubSecondValue_FormatsMilliseconds()
    {
        var input = new InputFile("input.mp4").Duration(TimeSpan.FromMilliseconds(250));

        Assert.Contains("-t 00:00:00.250", input.BuildArgs());
    }

    [Fact]
    public void BuildArgs_PlacesSeekLoopAndDurationBeforeInput()
    {
        var args = new InputFile("input.mp4")
            .Seek(TimeSpan.FromSeconds(5))
            .Loop(2)
            .Duration(TimeSpan.FromSeconds(10))
            .BuildArgs()
            .ToList();

        int inputIndex = args.FindIndex(a => a.StartsWith("-i ", StringComparison.Ordinal));
        Assert.True(inputIndex >= 0, "Expected an -i argument.");
        Assert.Equal("-ss 00:00:05.000", args[0]);
        Assert.Equal("-stream_loop 2", args[1]);
        Assert.Equal("-t 00:00:10.000", args[2]);
        Assert.Equal(3, inputIndex);
    }

    [Fact]
    public void Loop_Zero_MapsToInfiniteStreamLoop()
    {
        var args = new InputFile("input.mp4").Loop(0).BuildArgs().ToList();

        Assert.Contains("-stream_loop -1", args);
    }

    [Fact]
    public void Seek_Negative_ThrowsArgumentOutOfRange()
    {
        var input = new InputFile("input.mp4");

        var ex = Assert.Throws<ArgumentOutOfRangeException>(() => input.Seek(TimeSpan.FromSeconds(-1)));
        Assert.Equal("start", ex.ParamName);
    }

    [Fact]
    public void Seek_Zero_IsAccepted()
    {
        var input = new InputFile("input.mp4").Seek(TimeSpan.Zero);

        Assert.Contains("-ss 00:00:00.000", input.BuildArgs());
    }

    [Fact]
    public void Duration_Negative_ThrowsArgumentOutOfRange()
    {
        var input = new InputFile("input.mp4");

        var ex = Assert.Throws<ArgumentOutOfRangeException>(() => input.Duration(TimeSpan.FromSeconds(-1)));
        Assert.Equal("d", ex.ParamName);
    }

    [Fact]
    public void Duration_Zero_ThrowsArgumentOutOfRange()
    {
        var input = new InputFile("input.mp4");

        var ex = Assert.Throws<ArgumentOutOfRangeException>(() => input.Duration(TimeSpan.Zero));
        Assert.Equal("d", ex.ParamName);
    }
}
