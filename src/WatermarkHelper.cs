using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace FFmpegFluent;

/// <summary>
/// Defines the position where the watermark will be placed on the video.
/// </summary>
public enum WatermarkPosition
{
    /// <summary>Top-left corner of the video.</summary>
    TopLeft,
    /// <summary>Top-right corner of the video.</summary>
    TopRight,
    /// <summary>Bottom-left corner of the video.</summary>
    BottomLeft,
    /// <summary>Bottom-right corner of the video.</summary>
    BottomRight,
    /// <summary>Centre of the video.</summary>
    Center
}

/// <summary>
/// Helper class for adding watermarks to video files using FFmpeg.
/// Provides fluent API for configuring watermark position, opacity, scale, and executing the watermarking process.
/// </summary>
public sealed class WatermarkHelper
{
    private readonly string _inputPath;
    private readonly string _watermarkPath;
    private readonly string _outputPath;
    private WatermarkPosition _position = WatermarkPosition.BottomRight;
    private int _margin = 10;
    private double _opacity = 0.5;
    private double _scale = 0.2;

    /// <summary>
    /// Initializes a new instance of the <see cref="WatermarkHelper"/> class.
    /// </summary>
    /// <param name="inputPath">The path to the input video file.</param>
    /// <param name="watermarkPath">The path to the watermark image file.</param>
    /// <param name="outputPath">The path where the output video with watermark will be saved.</param>
    /// <exception cref="ArgumentNullException">Thrown when any of the paths is null.</exception>
    public WatermarkHelper(string inputPath, string watermarkPath, string outputPath)
    {
        _inputPath = inputPath ?? throw new ArgumentNullException(nameof(inputPath));
        _watermarkPath = watermarkPath ?? throw new ArgumentNullException(nameof(watermarkPath));
        _outputPath = outputPath ?? throw new ArgumentNullException(nameof(outputPath));
    }

    /// <summary>
    /// Sets the position and margin for the watermark.
    /// </summary>
    /// <param name="pos">The position where the watermark will be placed on the video.</param>
    /// <param name="margin">The margin in pixels from the edge of the video. Default is 10.</param>
    /// <returns>The current <see cref="WatermarkHelper"/> instance for method chaining.</returns>
    public WatermarkHelper At(WatermarkPosition pos, int margin = 10)
    {
        _position = pos;
        _margin = margin;
        return this;
    }

    /// <summary>
    /// Sets the opacity of the watermark.
    /// </summary>
    /// <param name="opacity">The opacity value between 0 (fully transparent) and 1 (fully opaque).</param>
    /// <returns>The current <see cref="WatermarkHelper"/> instance for method chaining.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when opacity is not between 0 and 1.</exception>
    public WatermarkHelper WithOpacity(double opacity)
    {
        if (opacity < 0 || opacity > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(opacity), "Opacity must be between 0 and 1");
        }
        _opacity = opacity;
        return this;
    }

    /// <summary>
    /// Sets the scale factor for the watermark.
    /// </summary>
    /// <param name="factor">The scaling factor for the watermark. Must be a positive value.</param>
    /// <returns>The current <see cref="WatermarkHelper"/> instance for method chaining.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when factor is not positive.</exception>
    public WatermarkHelper WithScale(double factor)
    {
        if (factor <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(factor), "Scale factor must be positive");
        }
        _scale = factor;
        return this;
    }

    /// <summary>
    /// Builds the FFmpeg filter complex string for applying the watermark.
    /// </summary>
    /// <returns>A filter complex string that can be used with FFmpeg to overlay the watermark on the video.</returns>
    public string BuildFilterComplex()
    {
        // Calculate position parameters based on watermark position
        string positionX, positionY;

        switch (_position)
        {
            case WatermarkPosition.TopLeft:
                positionX = _margin.ToString();
                positionY = _margin.ToString();
                break;
            case WatermarkPosition.TopRight:
                positionX = $"main_w-overlay_w-{_margin}";
                positionY = _margin.ToString();
                break;
            case WatermarkPosition.BottomLeft:
                positionX = _margin.ToString();
                positionY = $"main_h-overlay_h-{_margin}";
                break;
            case WatermarkPosition.BottomRight:
                positionX = $"main_w-overlay_w-{_margin}";
                positionY = $"main_h-overlay_h-{_margin}";
                break;
            case WatermarkPosition.Center:
                positionX = "(main_w-overlay_w)/2";
                positionY = "(main_h-overlay_h)/2";
                break;
            default:
                throw new InvalidOperationException("Unknown watermark position");
        }

        // Scale the watermark and apply opacity via an alpha channel mix before overlaying it.
        var scale = _scale.ToString(CultureInfo.InvariantCulture);
        var opacity = _opacity.ToString(CultureInfo.InvariantCulture);

        return $"[1:v]scale=iw*{scale}:-1,format=rgba,colorchannelmixer=aa={opacity}[wm];" +
               $"[0:v][wm]overlay={positionX}:{positionY}:format=auto,format=yuv420p[outv]";
    }

    /// <summary>
    /// Builds the complete FFmpeg command arguments array for executing the watermarking process.
    /// </summary>
    /// <returns>An array of strings containing all FFmpeg command arguments including input/output paths and filter configuration.</returns>
    public string[] BuildArguments()
    {
        return [
            "-y",
            "-i", _inputPath,
            "-i", _watermarkPath,
            "-filter_complex", BuildFilterComplex(),
            "-map", "[outv]",
            "-map", "0:a?",
            "-c:v", "libx264",
            "-crf", "23",
            "-preset", "fast",
            "-pix_fmt", "yuv420p",
            _outputPath
        ];
    }

    /// <summary>
    /// Asynchronously executes the FFmpeg process to apply the watermark to the video.
    /// </summary>
    /// <param name="ffmpegPath">The path to the FFmpeg executable. Defaults to "ffmpeg".</param>
    /// <param name="ct">Cancellation token for cancelling the operation.</param>
    /// <returns>A Task representing the asynchronous operation.</returns>
    /// <exception cref="OperationCanceledException">The operation was cancelled via the cancellation token.</exception>
    /// <exception cref="FFmpegException">Thrown when FFmpeg exits with a non-zero exit code.</exception>
    public async Task RunAsync(string ffmpegPath = "ffmpeg", CancellationToken ct = default)
    {
        var arguments = BuildArguments();

        var process = new System.Diagnostics.Process
        {
            StartInfo = new System.Diagnostics.ProcessStartInfo
            {
                FileName = ffmpegPath,
                // Arguments are escaped using ArgumentEscaper-style command-line rules:
                // values containing whitespace or special chars are wrapped in double quotes
                // with proper escaping (see ArgumentEscaper.EscapeArgument).
                Arguments = string.Join(" ", arguments.Select(a =>
                {
                    if (a.Contains(' ') || a.Contains('"') || a.Contains('\\'))
                    {
                        return ArgumentEscaper.EscapeArgument(a);
                    }
                    return a;
                })),
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            }
        };

        // Read stderr concurrently to avoid deadlock:
        // ffmpeg writes a lot of stderr; if we wait for exit first and the pipe
        // buffer (~64 KB) fills, ffmpeg blocks and WaitForExitAsync never completes.
        var stderrTask = Task.Run(async () =>
        {
            try
            {
                using var reader = process.StandardError;
                var sb = new StringBuilder();
                while (true)
                {
                    var line = await reader.ReadLineAsync().ConfigureAwait(false);
                    if (line is null) break;
                    sb.AppendLine(line);
                }
                return sb.ToString();
            }
            catch (OperationCanceledException)
            {
                throw;
            }
        }, ct);

        try
        {
            await Task.WhenAll(process.WaitForExitAsync(ct), stderrTask).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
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
            await process.WaitForExitAsync().ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            throw;
        }

        // Get the stderr that was read concurrently
        var stderr = stderrTask.IsCompleted ? stderrTask.Result : await stderrTask;

        if (process.ExitCode != 0)
        {
            throw new FFmpegException(
                $"{ffmpegPath} {string.Join(" ", arguments)}",
                process.ExitCode,
                stderr ?? string.Empty);
        }
    }
}