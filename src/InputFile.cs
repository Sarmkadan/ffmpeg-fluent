namespace FFmpegFluent;

/// <summary>
/// Represents an input file for FFmpeg with fluent-style modifiers.
/// </summary>
public sealed class InputFile
{
    private readonly List<string> _options = [];
    private TimeSpan? _start;
    private TimeSpan? _duration;
    private int? _loopCount;

    /// <summary>
    /// Gets the path to the input file.
    /// </summary>
    public string Path { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="InputFile"/> class.
    /// </summary>
    /// <param name="path">The path to the input file.</param>
    public InputFile(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        Path = path;
    }

    /// <summary>
    /// Sets the start time for the input file (-ss option).
    /// </summary>
    /// <param name="start">The start time. Must not be negative; values beyond 24 hours are allowed.</param>
    /// <returns>The current <see cref="InputFile"/> instance for fluent chaining.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="start"/> is negative.</exception>
    public InputFile Seek(TimeSpan start)
    {
        if (start < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(start), start, "Seek position must not be negative.");
        }

        _start = start;
        return this;
    }

    /// <summary>
    /// Sets the duration for the input file (-t option).
    /// </summary>
    /// <param name="d">The duration. Must be greater than zero; values beyond 24 hours are allowed.</param>
    /// <returns>The current <see cref="InputFile"/> instance for fluent chaining.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="d"/> is zero or negative.</exception>
    public InputFile Duration(TimeSpan d)
    {
        if (d <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(d), d, "Duration must be greater than zero.");
        }

        _duration = d;
        return this;
    }

    /// <summary>
    /// Sets the number of times the input file should be looped.
    /// </summary>
    /// <param name="times">The number of loops. Use 0 for infinite looping.</param>
    /// <returns>The current <see cref="InputFile"/> instance for fluent chaining.</returns>
    public InputFile Loop(int times)
    {
        _loopCount = times;
        return this;
    }

    /// <summary>
    /// Adds a custom option for the input file.
    /// </summary>
    /// <param name="key">The option key (e.g., "re").</param>
    /// <param name="value">The optional value. If null, only the key is added.</param>
    /// <returns>The current <see cref="InputFile"/> instance for fluent chaining.</returns>
    public InputFile Option(string key, string? value = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        _options.Add(value is null ? $"-{key}" : $"-{key} {ArgumentEscaper.EscapeArgument(value)}");
        return this;
    }

    /// <summary>
    /// Builds the FFmpeg arguments for this input file.
    /// </summary>
    /// <returns>An enumerable of argument strings in the correct order.</returns>
    public IEnumerable<string> BuildArgs()
    {
        // Add options that come before -i
        if (_start.HasValue)
        {
            yield return $"-ss {FormatTime(_start.Value)}";
        }

        if (_loopCount.HasValue)
        {
            yield return _loopCount.Value switch
            {
                0 => "-stream_loop -1",
                _ => $"-stream_loop {_loopCount.Value}"
            };
        }

        // Add custom options
        foreach (var option in _options)
        {
            yield return option;
        }

        if (_duration.HasValue)
        {
            yield return $"-t {FormatTime(_duration.Value)}";
        }

        // The -i option with the properly escaped file path
        yield return $"-i {ArgumentEscaper.EscapePath(Path)}";
    }

    private static string FormatTime(TimeSpan time)
    {
        // Format as HH:mm:ss.fff where HH is total hours (may exceed 23), not the 0-23 Hours component.
        return FormattableString.Invariant($"{(int)time.TotalHours:D2}:{time.Minutes:D2}:{time.Seconds:D2}.{time.Milliseconds:D3}");
    }
}
