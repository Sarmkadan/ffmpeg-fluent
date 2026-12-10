using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace FFmpegFluent
{
    /// <summary>
    /// Represents information about a media file.
    /// </summary>
    public sealed class MediaInfo
    {
        /// <summary>
        /// Gets the duration of the media file.
        /// </summary>
        public TimeSpan Duration { get; }

        /// <summary>
        /// Gets the bit rate of the media file.
        /// </summary>
        public long BitRate { get; }

        /// <summary>
        /// Gets the video codec of the media file, or null if no video codec is present.
        /// </summary>
        public string? VideoCodec { get; }

        /// <summary>
        /// Gets the audio codec of the media file, or null if no audio codec is present.
        /// </summary>
        public string? AudioCodec { get; }

        /// <summary>
        /// Gets the width of the video in the media file.
        /// </summary>
        public int Width { get; }

        /// <summary>
        /// Gets the height of the video in the media file.
        /// </summary>
        public int Height { get; }

        /// <summary>
        /// Gets the frame rate of the video in the media file.
        /// </summary>
        public double FrameRate { get; }

        /// <summary>
        /// Gets the number of audio channels in the media file.
        /// </summary>
        public int AudioChannels { get; }

        /// <summary>
        /// Gets the sample rate of the audio in the media file.
        /// </summary>
        public int SampleRate { get; }

        /// <summary>
        /// Gets the format name of the media file.
        /// </summary>
        public string FormatName { get; }

        private MediaInfo(
            TimeSpan duration,
            long bitRate,
            string? videoCodec,
            string? audioCodec,
            int width,
            int height,
            double frameRate,
            int audioChannels,
            int sampleRate,
            string formatName)
        {
            Duration = duration;
            BitRate = bitRate;
            VideoCodec = videoCodec;
            AudioCodec = audioCodec;
            Width = width;
            Height = height;
            FrameRate = frameRate;
            AudioChannels = audioChannels;
            SampleRate = sampleRate;
            FormatName = formatName;
        }

        /// <summary>
        /// Parses a ffprobe JSON string and returns a MediaInfo object.
        /// Uses tolerant property parsing: numeric properties that appear as strings
        /// (e.g. "48000") are parsed correctly, and missing properties default to safe values.
        /// </summary>
        /// <param name="json">The ffprobe JSON output as a string.</param>
        /// <returns>A MediaInfo object containing parsed information.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="json"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="json"/> is empty or whitespace.</exception>
        /// <exception cref="InvalidOperationException">Thrown when the JSON cannot be parsed.</exception>
        public static MediaInfo Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                throw new ArgumentException("JSON string must not be null or whitespace.", nameof(json));
            }

            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            // Parse format properties with tolerant parsing
            var format = root.GetProperty("format");
            long bitRate = TryParseBitRate(format);
            TimeSpan duration = TryParseDuration(format);
            string formatName = format.GetProperty("format_name").GetString() ?? "unknown";

            // Parse streams - collect first video and first audio stream
            string? videoCodec = null;
            string? audioCodec = null;
            int width = 0;
            int height = 0;
            double frameRate = 0.0;
            int audioChannels = 0;
            int sampleRate = 0;

            foreach (var stream in root.GetProperty("streams").EnumerateArray())
            {
                var codecType = stream.TryGetProperty("codec_type", out var ct) ? ct.GetString() : null;

                if (codecType == "video")
                {
                    // Take the first video stream only
                    if (videoCodec == null)
                    {
                        videoCodec = TryGetString(stream, "codec_name");
                        width = TryGetInt32(stream, "width");
                        height = TryGetInt32(stream, "height");

                        var rFrameRate = TryGetString(stream, "r_frame_rate");
                        if (rFrameRate != null)
                        {
                            var parts = rFrameRate.Split('/');
                            if (parts.Length == 2 &&
                                int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var numerator) &&
                                int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var denominator) &&
                                denominator != 0)
                            {
                                frameRate = (double)numerator / denominator;
                            }
                        }
                    }
                }
                else if (codecType == "audio")
                {
                    // Take the first audio stream only
                    if (audioCodec == null)
                    {
                        audioCodec = TryGetString(stream, "codec_name");
                        audioChannels = TryGetInt32(stream, "channels");
                        sampleRate = TryParseSampleRate(stream, "sample_rate");
                    }
                }
            }

            return new MediaInfo(
                duration,
                bitRate,
                videoCodec,
                audioCodec,
                width,
                height,
                frameRate,
                audioChannels,
                sampleRate,
                formatName);
        }

        /// <summary>
        /// Probes the media file at the specified path and returns information about it.
        /// </summary>
        /// <param name="filePath">The path to the media file to probe.</param>
        /// <param name="ffprobePath">The path to the ffprobe executable. Defaults to "ffprobe".</param>
        /// <param name="maxOutputSize">The maximum allowed output size in bytes for stdout and stderr. Defaults to 10 MB.</param>
        /// <param name="ct">A cancellation token to cancel the operation.</param>
        /// <returns>A MediaInfo object containing information about the media file.</returns>
        /// <exception cref="ArgumentException">Thrown when <paramref name="filePath"/> is null, empty, or whitespace.</exception>
        /// <exception cref="InvalidOperationException">Thrown when ffprobe fails, times out, or output exceeds <paramref name="maxOutputSize"/>.</exception>
        /// <exception cref="TimeoutException">Thrown when the ffprobe operation times out.</exception>
        public static async Task<MediaInfo> ProbeAsync(string filePath, string ffprobePath = "ffprobe", int maxOutputSize = 10 * 1024 * 1024, CancellationToken ct = default)
        {
            ArgumentException.ThrowIfNullOrEmpty(filePath);

            var escapedPath = ArgumentEscaper.EscapePath(filePath);

            var startInfo = new ProcessStartInfo
            {
                FileName = ffprobePath,
                Arguments = $"-v error -print_format json -show_format -show_streams {escapedPath}",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var process = new Process { StartInfo = startInfo };
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var timeout = TimeSpan.FromSeconds(10);
            cts.CancelAfter(timeout);

            try
            {
                process.Start();

                var outputTask = ReadStreamWithLimitAsync(process.StandardOutput.BaseStream, maxOutputSize, cts.Token);
                var errorTask = ReadStreamWithLimitAsync(process.StandardError.BaseStream, maxOutputSize, cts.Token);
                var exitedTask = process.WaitForExitAsync(cts.Token);

                // Wait for the process to exit first to avoid potential deadlocks
                await exitedTask.ConfigureAwait(false);

                string output;
                string error;

                try
                {
                    output = await outputTask.ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cts.IsCancellationRequested)
                {
                    throw new TimeoutException("ffprobe timed out while reading output.");
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException("Failed to read ffprobe output.", ex);
                }

                try
                {
                    error = await errorTask.ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cts.IsCancellationRequested)
                {
                    throw new TimeoutException("ffprobe timed out while reading error output.");
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException("Failed to read ffprobe error output.", ex);
                }

                if (process.ExitCode != 0)
                {
                    throw new InvalidOperationException($"ffprobe failed with exit code {process.ExitCode}. Error: {error}");
                }

                return Parse(output);
            }
            catch (Exception ex) when (ex is not InvalidOperationException and not TimeoutException)
            {
                throw new InvalidOperationException("Failed to probe media file.", ex);
            }
            finally
            {
                // Ensure the process has exited.
                if (!process.HasExited)
                {
                    process.Kill();
                }
            }
        }

        private static long TryParseBitRate(JsonElement format)
        {
            if (format.TryGetProperty("bit_rate", out var bitRateProp))
            {
                if (bitRateProp.ValueKind == JsonValueKind.Number)
                {
                    if (bitRateProp.TryGetInt64(out var parsed))
                    {
                        return parsed;
                    }
                }
                else if (bitRateProp.ValueKind == JsonValueKind.String)
                {
                    var value = bitRateProp.GetString();
                    if (long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
                    {
                        return parsed;
                    }
                }
            }
            return 0;
        }

        private static TimeSpan TryParseDuration(JsonElement format)
        {
            if (format.TryGetProperty("duration", out var durationProp))
            {
                if (durationProp.ValueKind == JsonValueKind.Number)
                {
                    if (durationProp.TryGetDouble(out var parsed))
                    {
                        return TimeSpan.FromSeconds(parsed);
                    }
                }
                else if (durationProp.ValueKind == JsonValueKind.String)
                {
                    var value = durationProp.GetString();
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
                    {
                        return TimeSpan.FromSeconds(parsed);
                    }
                }
            }
            return TimeSpan.Zero;
        }

        private static string? TryGetString(JsonElement stream, string propertyName)
        {
            if (stream.TryGetProperty(propertyName, out var prop))
            {
                return prop.GetString();
            }
            return null;
        }

        private static int TryGetInt32(JsonElement stream, string propertyName)
        {
            if (stream.TryGetProperty(propertyName, out var prop))
            {
                if (prop.ValueKind == JsonValueKind.Number)
                {
                    return prop.TryGetInt32(out var parsed) ? parsed : 0;
                }
                if (prop.ValueKind == JsonValueKind.String)
                {
                    return int.TryParse(prop.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0;
                }
                return 0;
            }
            return 0;
        }

        private static int TryParseSampleRate(JsonElement stream, string propertyName)
        {
            if (stream.TryGetProperty(propertyName, out var prop))
            {
                if (prop.ValueKind == JsonValueKind.Number)
                {
                    return prop.TryGetInt32(out var parsed) ? parsed : 0;
                }
                if (prop.ValueKind == JsonValueKind.String)
                {
                    var value = prop.GetString() ?? "0";
                    return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0;
                }
                return 0;
            }
            return 0;
        }

        private static async Task<string> ReadStreamWithLimitAsync(Stream stream, int maxBytes, CancellationToken ct)
        {
            if (stream == null)
                throw new ArgumentNullException(nameof(stream));

            var buffer = new byte[8192];
            using var ms = new MemoryStream();
            int readBytes;

            while ((readBytes = await stream.ReadAsync(buffer, 0, buffer.Length, ct).ConfigureAwait(false)) > 0)
            {
                // Check if we would exceed the limit
                if (ms.Length + readBytes > maxBytes)
                {
                    // We've exceeded the limit, we throw.
                    throw new InvalidOperationException($"Output exceeded {maxBytes} bytes.");
                }

                await ms.WriteAsync(buffer, 0, readBytes, ct).ConfigureAwait(false);
            }

            // We assume the output is UTF-8 (ffprobe outputs JSON in UTF-8)
            return Encoding.UTF8.GetString(ms.ToArray());
        }
    }
}