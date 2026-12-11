#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace FFmpegFluent;

/// <summary>
/// Represents a command to be executed with FFmpeg. This class provides a fluent API to build and execute FFmpeg commands.
/// </summary>
/// <example>
///
/// // Basic usage: convert input.mp4 to output.avi
/// var command = FFmpegCommand.Create()
///     .AddInput("input.mp4")
///     .AddOutput("output.avi");
///
/// // Two-pass encoding example
/// var logPath = Path.GetTempFileName();
/// var result = FFmpegCommand.Create()
///     .WithTwoPass(logPath)
///     .AddInput("input.mp4")
///     .AddOutput("output.h264", output =>
///     {
///         output.VideoCodec("libx264");
///         output.AudioCodec("aac");
///     })
///     .RunAsync();
///
/// // Filter graph example
/// var command = FFmpegCommand.Create()
///     .AddInput("input.mp4")
///     .WithFilterGraph(graph =>
///     {
///         graph.VideoFilter("scale=1280:720");
///         graph.AudioFilter("volume=2.0");
///     })
///     .AddOutput("output.mp4");
/// </example>
public sealed class FFmpegCommand
{
    private readonly IFFmpegLocator _locator;
    internal readonly List<InputFile> _inputs = [];
    internal readonly List<OutputFile> _outputs = [];
    internal readonly FilterGraph _filterGraph = new();
    internal readonly List<string> _globalOptions = [];
    internal string? _passLogFilePath;
    private bool _passLogFileOwned;
    private TimeSpan? _timeout;
    private TimeSpan? _gracefulStopPeriod;
    private TimeSpan? _expectedDuration;
    private VideoOptions? _pendingVideo;

    /// <summary>
    /// Initializes a new instance of the <see cref="FFmpegCommand"/> class.
    /// </summary>
    /// <param name="locator">The locator service to resolve FFmpeg executable paths.</param>
    private FFmpegCommand(IFFmpegLocator locator)
    {
        _locator = locator ?? throw new ArgumentNullException(nameof(locator));
    }

    /// <summary>
    /// Creates a new instance of the <see cref="FFmpegCommand"/> class using the default locator.
    /// </summary>
    /// <returns>A new instance of the <see cref="FFmpegCommand"/> class.</returns>
    public static FFmpegCommand Create() => new(FFmpegLocator.Instance);

    /// <summary>
    /// Creates a new instance of the <see cref="FFmpegCommand"/> class with a custom locator.
    /// </summary>
    /// <param name="locator">The locator service to resolve FFmpeg executable paths.</param>
    /// <returns>A new instance of the <see cref="FFmpegCommand"/> class.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="locator"/> is <see langword="null"/>.</exception>
    public static FFmpegCommand Create(IFFmpegLocator locator)
    {
        ArgumentNullException.ThrowIfNull(locator);
        return new FFmpegCommand(locator);
    }

    /// <summary>
    /// Adds an input file to the command.
    /// </summary>
    /// <param name="path">The path to the input file.</param>
    /// <param name="cfg">An optional configuration action for the input file.</param>
    /// <returns>The current instance of the <see cref="FFmpegCommand"/> class.</returns>
    public FFmpegCommand AddInput(string? path, Action<InputFile>? cfg = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var inputFile = new InputFile(path);
        cfg?.Invoke(inputFile);
        _inputs.Add(inputFile);
        return this;
    }

    /// <summary>
    /// Configures the filter graph for the command.
    /// </summary>
    /// <param name="cfg">An action to configure the filter graph.</param>
    /// <returns>The current instance of the <see cref="FFmpegCommand"/> class.</returns>
    public FFmpegCommand WithFilterGraph(Action<FilterGraph> cfg)
    {
        ArgumentNullException.ThrowIfNull(cfg);
        cfg(_filterGraph);
        return this;
    }

    /// <summary>
    /// Applies a preset's inputs, outputs and options to the command.
    /// </summary>
    /// <param name="preset">The preset to apply.</param>
    /// <returns>The current instance of the <see cref="FFmpegCommand"/> class.</returns>
    public FFmpegCommand ApplyPreset(IPreset preset)
    {
        ArgumentNullException.ThrowIfNull(preset);
        preset.Apply(this);
        return this;
    }

    /// <summary>
    /// Adds an output file to the command.
    /// </summary>
    /// <param name="path">The path to the output file.</param>
    /// <param name="cfg">An optional configuration action for the output file.</param>
    /// <returns>The current instance of the <see cref="FFmpegCommand"/> class.</returns>
    public FFmpegCommand AddOutput(string path, Action<OutputFile>? cfg = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var outputFile = new OutputFile(path);
        cfg?.Invoke(outputFile);
        if (_pendingVideo is not null)
        {
            outputFile.SetVideo(_pendingVideo);
            _pendingVideo = null;
        }
        _outputs.Add(outputFile);
        return this;
    }

    /// <summary>Configures immutable video options for the most recent output, or the next output when none exists.</summary>
    /// <param name="configure">The video options builder configuration.</param>
    /// <returns>The current command for further chaining.</returns>
    public FFmpegCommand WithVideo(Action<VideoOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = new VideoOptionsBuilder();
        configure(builder);
        var video = builder.Build();
        if (_outputs.Count == 0)
            _pendingVideo = video;
        else
            _outputs[^1].SetVideo(video);
        return this;
    }

    /// <summary>
    /// Adds a global option to the command.
    /// </summary>
    /// <param name="key">The key of the global option.</param>
    /// <param name="value">The value of the global option. Defaults to null.</param>
    /// <returns>The current instance of the <see cref="FFmpegCommand"/> class.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="key"/> is empty or whitespace.</exception>
    public FFmpegCommand GlobalOption(string key, string? value = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        _globalOptions.Add(value is null ? $"-{key}" : $"-{key} {ArgumentEscaper.EscapeArgument(value)}");
        return this;
    }

    /// <summary>
    /// Configures two-pass encoding for the command.
    /// </summary>
    /// <param name="logFilePath">Path prefix for FFmpeg's pass statistics files (FFmpeg writes <c>&lt;prefix&gt;-0.log</c> and <c>&lt;prefix&gt;-0.log.mbtree</c>). If null, a unique prefix under the temporary directory is generated; no file is created up front, and <see cref="RunTwoPassAsync"/> deletes the generated files afterwards.</param>
    /// <returns>The current instance of the <see cref="FFmpegCommand"/> class.</returns>
    /// <remarks>
    /// Two-pass encoding improves quality for variable bitrate codecs like libx264.
    /// Call <see cref="BuildPassArguments"/> to get the arguments for each pass, or <see cref="RunTwoPassAsync"/> to run both passes.
    /// </remarks>
    public FFmpegCommand WithTwoPass(string? logFilePath = null)
    {
        _passLogFileOwned = logFilePath is null;
        _passLogFilePath = logFilePath ?? Path.Combine(Path.GetTempPath(), $"ffmpeg-fluent-pass-{Guid.NewGuid():N}");
        return this;
    }

    /// <summary>
    /// Configures the maximum duration to allow for the command to complete.
    /// </summary>
    /// <param name="timeout">The maximum duration to allow for the command to complete.</param>
    /// <returns>The current instance of the <see cref="FFmpegCommand"/> class.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="timeout"/> is less than or equal to <see cref="TimeSpan.Zero"/>.</exception>
    public FFmpegCommand WithTimeout(TimeSpan timeout)
    {
        if (timeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout), "Timeout must be greater than zero.");
        }

        _timeout = timeout;
        return this;
    }

    /// <summary>
    /// Configures a graceful stop for cancellation and timeout: FFmpeg is asked to quit by writing <c>q</c> to its standard input before the process tree is killed.
    /// </summary>
    /// <param name="gracePeriod">How long to wait for FFmpeg to exit after <c>q</c> before killing it. Must be greater than zero.</param>
    /// <returns>The current instance of the <see cref="FFmpegCommand"/> class.</returns>
    /// <remarks>
    /// Killing FFmpeg mid-write can leave MP4/MOV outputs without a moov atom, so they cannot be played. FFmpeg finalizes the container when it receives <c>q</c>.
    /// Without this call, cancellation and timeout kill the process immediately.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="gracePeriod"/> is less than or equal to <see cref="TimeSpan.Zero"/>.</exception>
    public FFmpegCommand WithGracefulStop(TimeSpan gracePeriod)
    {
        if (gracePeriod <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(gracePeriod), "Grace period must be greater than zero.");
        }

        _gracefulStopPeriod = gracePeriod;
        return this;
    }

    /// <summary>
    /// Sets the expected total duration, so progress reports from <see cref="RunAsync(IProgress{FFmpegProgress}?, Action{FFmpegProgress}?, CancellationToken)"/> include <see cref="FFmpegProgress.Percent"/>.
    /// </summary>
    /// <param name="total">The expected duration of the output, such as the input's duration for a transcode. Must be greater than zero.</param>
    /// <returns>The current instance of the <see cref="FFmpegCommand"/> class.</returns>
    /// <remarks>
    /// Opt-in. Without it, <see cref="FFmpegProgress.Percent"/> stays null. Each report's percentage is <c>ProcessedTime / total * 100</c>, clamped to 0-100,
    /// so a processed time past <paramref name="total"/> reports 100. Only the <see cref="RunAsync(IProgress{FFmpegProgress}?, Action{FFmpegProgress}?, CancellationToken)"/> overload applies it.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="total"/> is less than or equal to <see cref="TimeSpan.Zero"/>.</exception>
    public FFmpegCommand WithExpectedDuration(TimeSpan total)
    {
        if (total <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(total), "Expected duration must be greater than zero.");
        }

        _expectedDuration = total;
        return this;
    }

    /// <summary>
    /// Builds the command line arguments for the specified encoding pass.
    /// </summary>
    /// <param name="pass">The pass number (1 or 2).</param>
    /// <returns>An <see cref="IEnumerable{T}"/> of <see cref="string"/> containing the arguments for the specified pass. Pass 1 ends with the null muxer and its sink (<c>/dev/null</c>, or <c>NUL</c> on Windows) and has no output path; pass 2 ends with the output path.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="pass"/> is not 1 or 2.</exception>
    /// <exception cref="InvalidOperationException">Thrown when <see cref="WithTwoPass"/> has not been called, or when the command does not have exactly one output.</exception>
    public IEnumerable<string> BuildPassArguments(int pass)
    {
        if (pass != 1 && pass != 2)
        {
            throw new ArgumentOutOfRangeException(nameof(pass), "Pass must be 1 or 2.");
        }

        if (_passLogFilePath == null)
        {
            throw new InvalidOperationException("Two-pass encoding not configured. Call WithTwoPass() first.");
        }

        if (_outputs.Count != 1)
        {
            throw new InvalidOperationException($"Two-pass encoding requires exactly one output, but the command has {_outputs.Count}.");
        }

        var args = new List<string>(_globalOptions);

        foreach (var input in _inputs)
        {
            args.AddRange(input.BuildArgs());
        }

        if (!_filterGraph.IsEmpty)
        {
            args.Add($"-filter_complex {ArgumentEscaper.EscapeFilterGraph(_filterGraph.Build())}");
        }

        // FFmpeg rejects options placed after the output file, so the pass options go before the output path.
        var output = _outputs[0];
        args.AddRange(output.BuildOptionArgs());

        args.Add("-pass");
        args.Add(pass.ToString(System.Globalization.CultureInfo.InvariantCulture));
        args.Add($"-passlogfile {ArgumentEscaper.EscapePath(_passLogFilePath)}");

        if (pass == 1)
        {
            // First pass: analyze and write stats, no audio, output discarded to the null muxer
            args.Add("-an");
            args.Add("-f");
            args.Add("null");
            args.Add(OperatingSystem.IsWindows() ? "NUL" : "/dev/null");
        }
        else
        {
            // Second pass: encode the real output using the stats from the first pass
            args.Add(ArgumentEscaper.EscapePath(output.Path));
        }

        return args;
    }

    /// <summary>
    /// Builds the command line arguments for the command.
    /// </summary>
    /// <returns>The command line arguments as a string.</returns>
    public string PreviewArguments() => BuildCommandLine();

    /// <summary>
    /// Builds the command line arguments for the command.
    /// </summary>
    /// <returns>The command line arguments as a string.</returns>
    public string BuildCommandLine()
    {
        var args = new List<string>(_globalOptions);

        foreach (var input in _inputs)
        {
            args.AddRange(input.BuildArgs());
        }

        if (!_filterGraph.IsEmpty)
        {
            args.Add($"-filter_complex {ArgumentEscaper.EscapeFilterGraph(_filterGraph.Build())}");
        }

        foreach (var output in _outputs)
        {
            args.AddRange(output.BuildArgs());
        }

        return string.Join(" ", args);
    }

    /// <summary>
    /// Runs the command asynchronously.
    /// </summary>
    /// <param name="progress">An optional progress reporter.</param>
    /// <param name="progressAction">An optional progress callback action.</param>
    /// <param name="ct">An optional cancellation token.</param>
    /// <returns>The exit code of the command.</returns>
    /// <remarks>
    /// When <see cref="WithExpectedDuration"/> was called, each report's <see cref="FFmpegProgress.Percent"/> is set before it reaches <paramref name="progress"/> or <paramref name="progressAction"/>.
    /// </remarks>
    /// <exception cref="TimeoutException">The configured timeout elapses before the command completes.</exception>
    public async Task<int> RunAsync(IProgress<FFmpegProgress>? progress = null, Action<FFmpegProgress>? progressAction = null, CancellationToken ct = default)
    {
        this.EnsureValid();

        if (_expectedDuration is { } total)
        {
            progress = progress is null ? null : WithPercentProgress(progress, total);
            progressAction = progressAction is null ? null : WithPercent(progressAction, total);
        }

        return await RunAsync(progress, progressAction, _timeout, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Computes the percentage of <paramref name="total"/> covered by <paramref name="processed"/>, clamped to 0-100.
    /// </summary>
    /// <param name="processed">The processed time reported by FFmpeg.</param>
    /// <param name="total">The expected duration. Must be greater than zero.</param>
    /// <returns>The percentage in the range 0 to 100.</returns>
    internal static double ComputePercent(TimeSpan processed, TimeSpan total)
    {
        return Math.Clamp((double)processed.Ticks / total.Ticks * 100, 0, 100);
    }

    /// <summary>
    /// Wraps a progress callback so each report has <see cref="FFmpegProgress.Percent"/> set from <paramref name="total"/> before it is forwarded.
    /// </summary>
    /// <param name="report">The callback to forward to.</param>
    /// <param name="total">The expected duration.</param>
    /// <returns>A callback that sets <see cref="FFmpegProgress.Percent"/> and then calls <paramref name="report"/>.</returns>
    internal static Action<FFmpegProgress> WithPercent(Action<FFmpegProgress> report, TimeSpan total)
    {
        return progress =>
        {
            progress.Percent = ComputePercent(progress.ProcessedTime, total);
            report(progress);
        };
    }

    /// <summary>
    /// Wraps a progress reporter so each report has <see cref="FFmpegProgress.Percent"/> set from <paramref name="total"/> before it is forwarded.
    /// </summary>
    /// <param name="progress">The reporter to forward to.</param>
    /// <param name="total">The expected duration.</param>
    /// <returns>A reporter that sets <see cref="FFmpegProgress.Percent"/> and then reports to <paramref name="progress"/>.</returns>
    internal static IProgress<FFmpegProgress> WithPercentProgress(IProgress<FFmpegProgress> progress, TimeSpan total)
    {
        return new DelegateProgress(WithPercent(progress.Report, total));
    }

    /// <summary>
    /// Runs the command asynchronously with a timeout.
    /// </summary>
    /// <param name="timeout">The maximum duration to allow for the command to complete. If null, no timeout is enforced.</param>
    /// <param name="ct">An optional cancellation token.</param>
    /// <returns>The exit code of the command.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="timeout"/> is negative.</exception>
    /// <exception cref="TimeoutException">The timeout elapses before the command completes.</exception>
    public Task<int> RunAsync(TimeSpan timeout, CancellationToken ct = default)
    {
        this.EnsureValid();
        if (timeout < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout), "Timeout must be non-negative.");
        }
        return RunAsync(null, null, timeout, ct);
    }

    /// <summary>
    /// Runs the command asynchronously with a timeout.
    /// </summary>
    /// <param name="timeout">The maximum duration to allow for the command to complete. If null, no timeout is enforced.</param>
    /// <param name="ct">An optional cancellation token.</param>
    /// <returns>The exit code of the command.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="timeout"/> is negative.</exception>
    /// <exception cref="TimeoutException">The timeout elapses before the command completes.</exception>
    public Task<int> RunAsync(TimeSpan? timeout, CancellationToken ct = default)
    {
        this.EnsureValid();
        if (timeout.HasValue && timeout.Value < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout), "Timeout must be non-negative.");
        }
        return RunAsync(null, null, timeout, ct);
    }

    /// <summary>
    /// Checks the video and audio options of every output and throws once with all problems, so FFmpeg is never launched with them.
    /// </summary>
    /// <exception cref="FFmpegOptionsValidationException">Thrown when any output has invalid video or audio options.</exception>
    private void EnsureOutputOptionsValid()
    {
        var errors = new List<string>();
        foreach (var output in _outputs)
        {
            foreach (var problem in output.Video.Validate())
            {
                errors.Add($"Output '{output.Path}': {problem}");
            }

            foreach (var problem in output.Audio.Validate())
            {
                errors.Add($"Output '{output.Path}': {problem}");
            }
        }

        if (errors.Count > 0)
        {
            throw new FFmpegOptionsValidationException(errors);
        }
    }

    /// <summary>
    /// Runs the command asynchronously with progress reporting and optional timeout.
    /// </summary>
    /// <param name="progress">An optional progress reporter.</param>
    /// <param name="progressAction">An optional progress callback action.</param>
    /// <param name="timeout">The maximum duration to allow for the command to complete. If null, no timeout is enforced.</param>
    /// <param name="ct">An optional cancellation token.</param>
    /// <returns>The exit code of the command.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="timeout"/> is negative.</exception>
    /// <exception cref="FFmpegOptionsValidationException">Thrown before FFmpeg starts when any output's video or audio options are invalid.</exception>
    public async Task<int> RunAsync(IProgress<FFmpegProgress>? progress, Action<FFmpegProgress>? progressAction, TimeSpan? timeout, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(_locator);
        EnsureOutputOptionsValid();

        if (timeout.HasValue && timeout.Value < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout), "Timeout must be non-negative.");
        }

        return await RunProcessAsync(BuildCommandLine(), progress, progressAction, timeout, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Runs two-pass encoding asynchronously: pass 1 analyzes the input and writes statistics, then pass 2 encodes the output using them.
    /// </summary>
    /// <param name="progress">An optional progress reporter. Both passes report to it, so the percentage starts again when pass 2 begins.</param>
    /// <param name="ct">An optional cancellation token. Cancelling either pass kills its FFmpeg process.</param>
    /// <returns>The exit code of pass 2.</returns>
    /// <exception cref="InvalidOperationException">Thrown when <see cref="WithTwoPass"/> has not been called, or the command does not have exactly one output.</exception>
    /// <exception cref="FFmpegOptionsValidationException">Thrown before FFmpeg starts when any output's video or audio options are invalid.</exception>
    /// <exception cref="TimeoutException">Thrown when the timeout set by <see cref="WithTimeout"/> elapses before either pass completes. The timeout applies to each pass separately.</exception>
    /// <exception cref="FFmpegException">Thrown when either pass exits with a non-zero code.</exception>
    /// <remarks>
    /// When <see cref="WithTwoPass"/> was called without a path, the statistics files generated for that prefix are deleted when this method returns,
    /// whether it succeeds or fails. Files at a caller-supplied path are left in place.
    /// </remarks>
    public async Task<int> RunTwoPassAsync(IProgress<FFmpegProgress>? progress = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(_locator);
        this.EnsureValid();
        EnsureOutputOptionsValid();

        // Builds both argument strings first, so a missing WithTwoPass call fails before FFmpeg starts.
        var pass1 = string.Join(" ", BuildPassArguments(1));
        var pass2 = string.Join(" ", BuildPassArguments(2));

        try
        {
            await RunProcessAsync(pass1, progress, null, _timeout, ct).ConfigureAwait(false);
            return await RunProcessAsync(pass2, progress, null, _timeout, ct).ConfigureAwait(false);
        }
        finally
        {
            if (_passLogFileOwned && _passLogFilePath is { } generatedPrefix)
            {
                DeletePassLogFiles(generatedPrefix);
            }
        }
    }

    /// <summary>
    /// Deletes the file at <paramref name="prefix"/> and every file FFmpeg derives from it (<c>&lt;prefix&gt;-N.log</c>, <c>&lt;prefix&gt;-N.log.mbtree</c>).
    /// Cleanup is best-effort: a file that cannot be deleted is skipped so it does not hide the result of the encode.
    /// </summary>
    /// <param name="prefix">The pass log prefix generated by <see cref="WithTwoPass"/>.</param>
    private static void DeletePassLogFiles(string prefix)
    {
        var directory = Path.GetDirectoryName(prefix);
        var name = Path.GetFileName(prefix);
        var candidates = new List<string> { prefix };

        if (!string.IsNullOrEmpty(directory) && Directory.Exists(directory))
        {
            candidates.AddRange(Directory.EnumerateFiles(directory, name + "-*"));
        }

        foreach (var file in candidates)
        {
            try
            {
                File.Delete(file);
            }
            catch (IOException)
            {
                // Best-effort cleanup; the encode result takes precedence.
            }
            catch (UnauthorizedAccessException)
            {
                // Best-effort cleanup; the encode result takes precedence.
            }
        }
    }

    /// <summary>
    /// Starts an FFmpeg process with the given argument string, reports its progress, and waits for it to exit.
    /// </summary>
    /// <param name="arguments">The complete argument string passed to FFmpeg.</param>
    /// <param name="progress">An optional progress reporter.</param>
    /// <param name="progressAction">An optional progress callback action.</param>
    /// <param name="timeout">The maximum duration to allow for the process to complete. If null, no timeout is enforced.</param>
    /// <param name="ct">An optional cancellation token.</param>
    /// <returns>The exit code of the process.</returns>
    /// <exception cref="TimeoutException">The timeout elapses before the process completes.</exception>
    /// <exception cref="FFmpegException">The process exits with a non-zero code.</exception>
    private async Task<int> RunProcessAsync(string arguments, IProgress<FFmpegProgress>? progress, Action<FFmpegProgress>? progressAction, TimeSpan? timeout, CancellationToken ct)
    {
        using var process = new Process
        {
            StartInfo =
            {
                FileName = _locator.FFmpegPath,
                Arguments = arguments,
                RedirectStandardError = true,
                RedirectStandardInput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            }
        };

        process.Start();

        if (_gracefulStopPeriod is null)
        {
            // Closing stdin makes an interactive prompt such as "Overwrite? [y/N]" fail fast instead of blocking on the open pipe.
            process.StandardInput.Close();
        }

        using var timeoutCts = timeout.HasValue
            ? CancellationTokenSource.CreateLinkedTokenSource(ct)
            : null;
        timeoutCts?.CancelAfter(timeout!.Value);
        var executionToken = timeoutCts?.Token ?? ct;

        var stderrLines = new Queue<string>();
        var stderrReadTask = Task.Run(async () =>
        {
            try
            {
                while (true)
                {
                    var line = await process.StandardError.ReadLineAsync(executionToken).ConfigureAwait(false);
                    if (line is null)
                    {
                        break;
                    }

                    stderrLines.Enqueue(line);

                    if (progress != null && FFmpegProgress.TryParse(line, out var ffmpegProgress) && ffmpegProgress != null)
                    {
                        progress.Report(ffmpegProgress);
                    }

                    if (progressAction != null && FFmpegProgress.TryParse(line, out var ffmpegProgress2) && ffmpegProgress2 != null)
                    {
                        progressAction(ffmpegProgress2);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Expected when cancellation is requested
            }
        }, executionToken);

        try
        {
            await Task.WhenAll(
                process.WaitForExitAsync(executionToken),
                stderrReadTask
            ).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
            {
                var exitedGracefully = _gracefulStopPeriod is { } gracePeriod
                    && await TryStopGracefullyAsync(process, gracePeriod).ConfigureAwait(false);

                if (!exitedGracefully && !process.HasExited)
                {
                    try
                    {
                        process.Kill(entireProcessTree: true);
                    }
                    catch (InvalidOperationException)
                    {
                        // The process exited between the HasExited check and Kill; nothing left to stop.
                    }
                }
            }
            await process.WaitForExitAsync().ConfigureAwait(false);

            if (timeoutCts?.IsCancellationRequested == true && !ct.IsCancellationRequested)
            {
                var commandLine = $"{_locator.FFmpegPath} {arguments}";
                throw new TimeoutException($"FFmpeg command timed out after {timeout!.Value}: {commandLine}");
            }
            
            ct.ThrowIfCancellationRequested();
        }

        return await GetResultAsync(process, stderrLines, arguments).ConfigureAwait(false);
    }

    /// <summary>
    /// Writes <c>q</c> to the process's standard input and waits for it to exit.
    /// </summary>
    /// <param name="process">The running FFmpeg process whose standard input is still open.</param>
    /// <param name="gracePeriod">How long to wait for the process to exit after <c>q</c>.</param>
    /// <returns><see langword="true"/> if the process exited within <paramref name="gracePeriod"/>; otherwise <see langword="false"/>.</returns>
    private static async Task<bool> TryStopGracefullyAsync(Process process, TimeSpan gracePeriod)
    {
        try
        {
            await process.StandardInput.WriteAsync("q").ConfigureAwait(false);
            await process.StandardInput.FlushAsync().ConfigureAwait(false);
        }
        catch (IOException)
        {
            // The pipe is already closed, so the process is exiting on its own; the wait below decides the outcome.
        }

        using var graceCts = new CancellationTokenSource(gracePeriod);
        try
        {
            await process.WaitForExitAsync(graceCts.Token).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private async Task<int> GetResultAsync(Process process, Queue<string> stderrLines, string arguments)
    {
        if (process.ExitCode != 0)
        {
            var errorMessage = string.Join(Environment.NewLine, stderrLines);
            throw new FFmpegException(arguments, process.ExitCode, errorMessage);
        }

        return process.ExitCode;
    }

    /// <summary>
    /// Adapts an <see cref="Action{T}"/> to <see cref="IProgress{T}"/> without marshalling to a synchronization context.
    /// </summary>
    private sealed class DelegateProgress(Action<FFmpegProgress> report) : IProgress<FFmpegProgress>
    {
        public void Report(FFmpegProgress value) => report(value);
    }
}
