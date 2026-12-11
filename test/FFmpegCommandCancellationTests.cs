#nullable enable

using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace FFmpegFluent;

/// <summary>
/// Ad-hoc tests for cancellation and process termination behavior.
/// </summary>
public static class FFmpegCommandCancellationTests
{
    /// <summary>
    /// Runs all cancellation tests.
    /// </summary>
    public static async Task RunTests()
    {
        Console.WriteLine("Running FFmpegCommandCancellationTests...");
        await TestCancellationKillsProcessTree();
        Console.WriteLine("All cancellation tests passed.");
    }

    private static async Task TestCancellationKillsProcessTree()
    {
        // Use a long-running dummy process to simulate ffmpeg
        var startInfo = new ProcessStartInfo
        {
            FileName = OperatingSystem.IsWindows() ? "ping" : "sleep",
            Arguments = OperatingSystem.IsWindows() ? "-t 127.0.0.1" : "300",
            RedirectStandardError = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var process = new Process { StartInfo = startInfo };
        process.Start();

        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        
        try
        {
            await Task.Run(async () =>
            {
                try
                {
                    await process.WaitForExitAsync(cts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    // Expected
                }
            }).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
            await process.WaitForExitAsync().ConfigureAwait(false);
        }

        if (process.HasExited)
        {
            Console.WriteLine("  [PASS] Process was successfully killed and exited after cancellation.");
        }
        else
        {
            Console.WriteLine("  [FAIL] Process did not exit after cancellation.");
            throw new Exception("Test failed: process still running.");
        }
    }
}

/// <summary>
/// Tests that <see cref="FFmpegCommand.WithGracefulStop"/> asks FFmpeg to quit with <c>q</c> instead of killing it.
/// </summary>
/// <remarks>
/// The fake FFmpeg is a bash script that writes a marker file and exits 0 only when it reads <c>q</c> on stdin.
/// A kill would leave no marker, so the marker's presence shows that the graceful path ran and the process was not killed.
/// The tests return without running on Windows.
/// </remarks>
public sealed class FFmpegCommandGracefulStopTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"ffmpeg-fluent-graceful-{Guid.NewGuid():N}");
    private readonly string _script;
    private readonly string _marker;

    public FFmpegCommandGracefulStopTests()
    {
        Directory.CreateDirectory(_directory);
        _script = Path.Combine(_directory, "fake-ffmpeg.sh");
        _marker = Path.Combine(_directory, "quit-received");

        if (!OperatingSystem.IsWindows())
        {
            File.WriteAllText(_script, $"""
                #!/bin/bash
                while IFS= read -r -n 1 c; do
                  if [ "$c" = "q" ]; then
                    : > '{_marker}'
                    exit 0
                  fi
                done
                sleep 60
                """);
            File.SetUnixFileMode(_script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public async Task Timeout_WithGracefulStop_SendsQuitAndDoesNotKill()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var command = CreateCommand()
            .WithTimeout(TimeSpan.FromMilliseconds(300))
            .WithGracefulStop(TimeSpan.FromSeconds(10));

        await Assert.ThrowsAsync<TimeoutException>(() => command.RunAsync());

        Assert.True(File.Exists(_marker), "FFmpeg did not receive 'q', so the process was killed.");
    }

    [Fact]
    public async Task Cancellation_WithGracefulStop_SendsQuitAndDoesNotKill()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        var command = CreateCommand().WithGracefulStop(TimeSpan.FromSeconds(10));

        await Assert.ThrowsAsync<OperationCanceledException>(() => command.RunAsync(ct: cts.Token));

        Assert.True(File.Exists(_marker), "FFmpeg did not receive 'q', so the process was killed.");
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private FFmpegCommand CreateCommand() =>
        FFmpegCommand.Create(new ScriptLocator(_script))
            .AddInput("in.mp4")
            .AddOutput("out.mp4");

    private sealed class ScriptLocator(string ffmpegPath) : IFFmpegLocator
    {
        public string FFmpegPath => ffmpegPath;

        public string FFprobePath => "ffprobe";

        public FFmpegVersion Version => new(6, 0, 0);

        public FFmpegVersion FFprobeVersion => new(6, 0, 0);

        public FFmpegCommand CreateCommand() => FFmpegCommand.Create(this);
    }
}
