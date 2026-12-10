using System.Globalization;
using System.Text.RegularExpressions;

namespace FFmpegFluent;

/// <summary>
/// Represents FFmpeg processing progress information parsed from stderr output.
/// </summary>
public sealed partial class FFmpegProgress
{
    /// <summary>
    /// Gets the processed time.
    /// </summary>
    public TimeSpan ProcessedTime { get; set; }

    /// <summary>
    /// Gets the frames per second, or null if not available.
    /// </summary>
    public double? Fps { get; set; }

    /// <summary>
    /// Gets the bitrate, or null if not available.
    /// </summary>
    public string? Bitrate { get; set; }

    /// <summary>
    /// Gets the frame count, or null if not available.
    /// </summary>
    public long? FrameCount { get; set; }

    /// <summary>
    /// Gets the speed multiplier (e.g., 2.3x), or null if not available.
    /// </summary>
    public double? SpeedX { get; set; }

    /// <summary>
    /// Gets the percentage complete (0-100), or null if total duration is unknown (e.g., live inputs, pipes, or streams without duration).
    /// </summary>
    public double? Percent { get; set; }

    /// <summary>
    /// Returns a string representation of the FFmpeg progress.
    /// </summary>
    /// <returns>A string representation of the FFmpeg progress.</returns>
    public override string ToString() => $"FFmpegProgress {{ ProcessedTime = {ProcessedTime}, Fps = {Fps}, Bitrate = {Bitrate}, FrameCount = {FrameCount}, SpeedX = {SpeedX} }}";

    /// <summary>
    /// Attempts to parse an FFmpeg progress line from stderr output.
    /// </summary>
    /// <remarks>
    /// This method is tolerant of unparsable or absent progress output. Unknown keys are ignored,
    /// 'N/A' values are mapped to null, and percentage is reported as nullable when total duration
    /// is unknown (e.g., live inputs, pipes, or streams without duration).
    /// Returns false if the input is null, empty, or whitespace, or if no valid progress fields were parsed.
    /// Negative or invalid numeric values (e.g., frame=-1) are mapped to null.
    /// </remarks>
    /// <param name="ffmpegStdErrLine">The stderr line to parse.</param>
    /// <param name="progress">The parsed progress, or null if the line is empty/whitespace or parsing failed.</param>
    /// <param name="rawLine">Optional. If provided, receives the raw input line for fallback observation.</param>
    /// <returns>True if parsing succeeded and at least one field was populated; otherwise, false.</returns>
    public static bool TryParse(string? ffmpegStdErrLine, out FFmpegProgress? progress, out string? rawLine)
    {
        if (string.IsNullOrWhiteSpace(ffmpegStdErrLine))
        {
            rawLine = null;
            progress = null;
            return false;
        }

        rawLine = ffmpegStdErrLine;
        var result = new FFmpegProgress();
        if (ParseInto(ffmpegStdErrLine, result))
        {
            progress = result;
            return true;
        }

        progress = null;
        return false;
    }

    /// <summary>
    /// Attempts to parse an FFmpeg progress line from stderr output.
    /// </summary>
    /// <param name="ffmpegStdErrLine">The stderr line to parse.</param>
    /// <param name="progress">The parsed progress, or null if parsing failed.</param>
    /// <returns>True if parsing succeeded; otherwise, false.</returns>
    public static bool TryParse(string ffmpegStdErrLine, out FFmpegProgress? progress)
    {
        return TryParse(ffmpegStdErrLine, out progress, out _);
    }

    /// <summary>
    /// Attempts to parse an FFmpeg progress line and merge its fields into an existing progress instance in place.
    /// </summary>
    /// <remarks>
    /// Only the fields present in <paramref name="line"/> are changed; all other fields of <paramref name="current"/>
    /// keep their previous values, so successive calls accumulate state (for example, a later line containing only
    /// <c>frame=</c> leaves an earlier <c>fps=</c> untouched). Values are parsed with the same rules as
    /// <see cref="TryParse(string, out FFmpegProgress?)"/>: 'N/A' maps to null, negative or non-finite numbers map to null,
    /// and percentage is clamped to 100.
    /// Nothing is modified and false is returned if <paramref name="line"/> is null, empty, or whitespace, or if
    /// <paramref name="current"/> is null.
    /// </remarks>
    /// <param name="line">The stderr or <c>-progress</c> line to parse.</param>
    /// <param name="current">The instance to update in place. Passing null returns false.</param>
    /// <returns>True if parsing succeeded and at least one field was updated on <paramref name="current"/>; otherwise, false.</returns>
    public static bool TryParse(string line, FFmpegProgress current)
    {
        if (current is null || string.IsNullOrWhiteSpace(line))
        {
            return false;
        }

        return ParseInto(line, current);
    }

    /// <summary>
    /// Parses every recognised field in <paramref name="line"/> and writes the values that were found into <paramref name="target"/>.
    /// </summary>
    /// <returns>True if at least one field was found; otherwise, false.</returns>
    private static bool ParseInto(string line, FFmpegProgress target)
    {
        var updated = false;

        // Parse frame count
        var frameMatch = FrameRegex().Match(line);
        if (frameMatch.Success && long.TryParse(frameMatch.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var frameValue))
        {
            // Guard against negative values
            target.FrameCount = frameValue < 0 ? (long?)null : frameValue;
            updated = true;
        }

        // Parse processed time from stderr time= or -progress out_time keys
        var processedTime = ParseProcessedTime(line);
        if (processedTime.HasValue)
        {
            target.ProcessedTime = processedTime.Value;
            updated = true;
        }

        // Parse fps
        var fpsMatch = FpsRegex().Match(line);
        if (fpsMatch.Success && double.TryParse(fpsMatch.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var fpsValue))
        {
            // Guard against negative, infinity, and NaN values
            target.Fps = IsNonNegativeFinite(fpsValue) ? fpsValue : (double?)null;
            updated = true;
        }

        // Parse bitrate - handle N/A values
        var bitrateMatch = BitrateRegex().Match(line);
        if (bitrateMatch.Success)
        {
            var bitrateValue = bitrateMatch.Groups[1].Value.Trim();
            // Map "N/A" to null
            target.Bitrate = string.Equals(bitrateValue, "N/A", StringComparison.OrdinalIgnoreCase) ? null : bitrateValue;
            updated = true;
        }

        // Parse speed
        var speedMatch = SpeedRegex().Match(line);
        if (speedMatch.Success && double.TryParse(speedMatch.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var speedValue))
        {
            // Guard against negative, infinity, and NaN values
            target.SpeedX = IsNonNegativeFinite(speedValue) ? speedValue : (double?)null;
            updated = true;
        }

        // Parse size - N/A is ignored as it's not a standard progress field
        var sizeMatch = SizeRegex().Match(line);
        if (sizeMatch.Success && !string.Equals(sizeMatch.Groups[1].Value.Trim(), "N/A", StringComparison.OrdinalIgnoreCase))
        {
            // size is available but we don't currently track it
            updated = true;
        }

        // Parse percentage (when total duration is known)
        var percentMatch = PercentRegex().Match(line);
        if (percentMatch.Success && double.TryParse(percentMatch.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var percentValue))
        {
            // Guard against negative, infinity, and NaN values, then clamp to 0-100
            target.Percent = IsNonNegativeFinite(percentValue) ? Math.Min(percentValue, 100) : (double?)null;
            updated = true;
        }

        return updated;
    }

    private static TimeSpan? ParseProcessedTime(string line)
    {
        // Stderr status line: "time=HH:MM:SS.cc". The lookbehind stops it from matching "out_time=".
        var match = TimeRegex().Match(line);
        if (match.Success)
        {
            return ParseTime(match.Groups[1].Value);
        }

        // -progress output. ffmpeg's out_time_ms is microseconds despite its name, so both keys use the same parser.
        match = OutTimeUsRegex().Match(line);
        if (match.Success && TryParseMicroseconds(match.Groups[1].Value, out var fromUs))
        {
            return fromUs;
        }

        match = OutTimeMsRegex().Match(line);
        if (match.Success && TryParseMicroseconds(match.Groups[1].Value, out var fromMs))
        {
            return fromMs;
        }

        match = OutTimeRegex().Match(line);
        if (match.Success)
        {
            return ParseTime(match.Groups[1].Value);
        }

        return null;
    }

    private static bool IsNonNegativeFinite(double value)
    {
        return !double.IsInfinity(value) && !double.IsNaN(value) && value >= 0;
    }

    private static TimeSpan ParseTime(string timeString)
    {
        var parts = timeString.Split(new[] { ':', '.' }, StringSplitOptions.RemoveEmptyEntries);

        if (parts.Length < 3)
        {
            throw new FormatException("Invalid time format");
        }

        var hours = int.Parse(parts[0], CultureInfo.InvariantCulture);
        var minutes = int.Parse(parts[1], CultureInfo.InvariantCulture);
        var seconds = int.Parse(parts[2], CultureInfo.InvariantCulture);

        // The fractional part is a decimal fraction of a second, not milliseconds:
        // ffmpeg prints centiseconds ("10.50" = 10 s 500 ms), so scale by digit count.
        var milliseconds = 0;
        if (parts.Length > 3)
        {
            var fraction = parts[3];
            var fractionValue = int.Parse(fraction, CultureInfo.InvariantCulture);
            milliseconds = (int)Math.Round(fractionValue * 1000 / Math.Pow(10, fraction.Length));
        }

        return new TimeSpan(0, hours, minutes, seconds, milliseconds);
    }

    private static bool TryParseMicroseconds(string microsecondsString, out TimeSpan result)
    {
        result = default;

        // One microsecond is 10 ticks; reject values that would overflow TimeSpan.
        const long TicksPerMicrosecond = 10;
        if (!long.TryParse(microsecondsString, NumberStyles.Integer, CultureInfo.InvariantCulture, out var microseconds)
            || microseconds > TimeSpan.MaxValue.Ticks / TicksPerMicrosecond)
        {
            return false;
        }

        result = TimeSpan.FromTicks(microseconds * TicksPerMicrosecond);
        return true;
    }

    [GeneratedRegex(@"frame=\s*(-?\d+)")]
    private static partial Regex FrameRegex();

    [GeneratedRegex(@"(?<![A-Za-z_])time=(\d{2}:\d{2}:\d{2}\.\d{2,})")]
    private static partial Regex TimeRegex();

    [GeneratedRegex(@"out_time=(\d{2}:\d{2}:\d{2}\.\d{2,})")]
    private static partial Regex OutTimeRegex();

    [GeneratedRegex(@"out_time_us=(\d+)")]
    private static partial Regex OutTimeUsRegex();

    [GeneratedRegex(@"out_time_ms=(\d+)")]
    private static partial Regex OutTimeMsRegex();

    [GeneratedRegex(@"fps=\s*(-?[\d.]+)")]
    private static partial Regex FpsRegex();

    [GeneratedRegex(@"bitrate=\s*([^\s]+)")]
    private static partial Regex BitrateRegex();

    [GeneratedRegex(@"speed=\s*(-?[\d.]+)x")]
    private static partial Regex SpeedRegex();

    [GeneratedRegex(@"size=\s*([^\s]+)")]
    private static partial Regex SizeRegex();

    [GeneratedRegex(@"L?percentage=\s*(-?[\d.]+)")]
    private static partial Regex PercentRegex();
}
