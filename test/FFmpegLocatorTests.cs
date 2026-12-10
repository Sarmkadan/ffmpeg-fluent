#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;

namespace FFmpegFluent;

/// <summary>
/// Ad-hoc unit tests for <see cref="FFmpegLocator"/>.
/// </summary>
public static class FFmpegLocatorTests
{
    public static void RunAll()
    {
        Console.WriteLine("=== FFmpegLocator Tests ===");
        TestTryLocateDoesNotThrow();
        TestTryLocateReturnsPathWhenFound();
        TestExceptionContainsSearchedLocations();
        TestCapturingLoggerReceivesLocationDiagnostics();
        TestParseVersion_Basic();
        TestParseVersion_NvPrefix();
        TestParseVersion_7_0_NoPatch();
        TestParseVersion_WithBuild();
        TestParseVersion_GarbageInput();
        Console.WriteLine("=== FFmpegLocator Tests Complete ===");
    }

    private static void TestTryLocateDoesNotThrow()
    {
        var locator = new FFmpegLocator();
        try
        {
            var _ = locator.TryLocate(out var _);
            Console.WriteLine("[PASS] TryLocate executed without throwing.");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[FAIL] TryLocate threw an exception: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private static void TestTryLocateReturnsPathWhenFound()
    {
        var locator = new FFmpegLocator();
        if (locator.TryLocate(out var path) && !string.IsNullOrEmpty(path))
        {
            Console.WriteLine($"[PASS] TryLocate returned path: {path}");
        }
        else
        {
            Console.WriteLine("[SKIP] TryLocate did not find ffmpeg (expected if not in PATH).");
        }
    }

    private static void TestExceptionContainsSearchedLocations()
    {
        try
        {
            var locator = new FFmpegLocator();
            var _ = locator.FFmpegPath;
            Console.WriteLine("[SKIP] FFmpegNotFoundException not triggered (ffmpeg found in PATH).");
        }
        catch (FFmpegNotFoundException ex)
        {
            if (ex.SearchedLocations.Length > 0 && ex.Message.Contains("Searched locations:"))
            {
                Console.WriteLine($"[PASS] FFmpegNotFoundException contains searched locations: {string.Join(", ", ex.SearchedLocations)}");
            }
            else
            {
                Console.WriteLine("[FAIL] FFmpegNotFoundException missing searched locations or message format.");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[INFO] Other exception: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private static void TestCapturingLoggerReceivesLocationDiagnostics()
    {
        var originalPath = Environment.GetEnvironmentVariable("PATH");
        var originalFFmpegPath = Environment.GetEnvironmentVariable("FFMPEG_PATH");
        var tempDirectory = Path.Combine(Path.GetTempPath(), $"ffmpeg-locator-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDirectory);

        try
        {
            var ffmpegPath = Path.Combine(tempDirectory,
                RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "ffmpeg.exe" : "ffmpeg");
            var ffprobePath = Path.Combine(tempDirectory,
                RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "ffprobe.exe" : "ffprobe");
            File.WriteAllText(ffmpegPath, string.Empty);
            File.WriteAllText(ffprobePath, string.Empty);

            var logger = new CapturingLogger();
            var located = new FFmpegLocator(ffmpegPath, ffprobePath, logger).TryLocate(out _);

            Environment.SetEnvironmentVariable("FFMPEG_PATH", null);
            Environment.SetEnvironmentVariable("PATH", tempDirectory);
            _ = new FFmpegLocator(logger).TryLocate(out _);

            var debugCandidate = logger.Entries.Any(entry =>
                entry.Level == LogLevel.Debug && entry.Properties.ContainsKey("CandidatePath"));
            var chosenPath = logger.Entries.Any(entry =>
                entry.Level == LogLevel.Information && Equals(entry.Properties["Path"], Path.GetFullPath(ffmpegPath)));

            File.Delete(ffmpegPath);
            _ = new FFmpegLocator(logger).TryLocate(out _);
            var notFound = logger.Entries.Any(entry =>
                entry.Level == LogLevel.Warning &&
                entry.Properties.TryGetValue("SearchedLocations", out var value) &&
                value is IReadOnlyCollection<string> locations && locations.Count > 0);

            if (located && debugCandidate && chosenPath && notFound)
            {
                Console.WriteLine("[PASS] ILogger captured Debug, Information, and structured Warning diagnostics.");
            }
            else
            {
                Console.WriteLine("[FAIL] ILogger did not capture all expected location diagnostics.");
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("PATH", originalPath);
            Environment.SetEnvironmentVariable("FFMPEG_PATH", originalFFmpegPath);
            Directory.Delete(tempDirectory, recursive: true);
        }
    }

    // --- ParseVersion tests ---

    private static void TestParseVersion_Basic()
    {
        // ffmpeg version 5.1.2-0+deb12u1
        var output = "ffmpeg version 5.1.2-0+deb12u1 Copyright (c) 2000-2023 the FFmpeg developers";
        var version = FFmpegLocator.ParseVersion(output);
        if (version.Major == 5 && version.Minor == 1 && version.Patch == 2 && version.Build == null)
        {
            Console.WriteLine("[PASS] TestParseVersion_Basic: parsed 5.1.2 with null build");
        }
        else
        {
            Console.WriteLine($"[FAIL] TestParseVersion_Basic: expected Major=5 Minor=1 Patch=2 Build=null, got Major={version.Major} Minor={version.Minor} Patch={version.Patch} Build={version.Build}");
        }
    }

    private static void TestParseVersion_NvPrefix()
    {
        // ffmpeg version n6.0-3-g8b7c9d
        var output = "ffmpeg version n6.0-3-g8b7c9d123 Copyright (c) 2000-2023 the FFmpeg developers";
        var version = FFmpegLocator.ParseVersion(output);
        if (version.Major == 6 && version.Minor == 0 && version.Patch == 3 && version.Build == null)
        {
            Console.WriteLine("[PASS] TestParseVersion_NvPrefix: parsed n6.0.3 with null build");
        }
        else
        {
            Console.WriteLine($"[FAIL] TestParseVersion_NvPrefix: expected Major=6 Minor=0 Patch=3 Build=null, got Major={version.Major} Minor={version.Minor} Patch={version.Patch} Build={version.Build}");
        }
    }

    private static void TestParseVersion_7_0_NoPatch()
    {
        // ffmpeg version 7.0 - only major.minor, no patch number
        var output = "ffmpeg version 7.0 Copyright (c) 2000-2023 the FFmpeg developers";
        var version = FFmpegLocator.ParseVersion(output);
        if (version.Major == 7 && version.Minor == 0 && version.Patch == 0 && version.Build == null)
        {
            Console.WriteLine("[PASS] TestParseVersion_7_0_NoPatch: parsed 7.0 with patch=0 and null build");
        }
        else
        {
            Console.WriteLine($"[FAIL] TestParseVersion_7_0_NoPatch: expected Major=7 Minor=0 Patch=0 Build=null, got Major={version.Major} Minor={version.Minor} Patch={version.Patch} Build={version.Build}");
        }
    }

    private static void TestParseVersion_WithBuild()
    {
        // ffmpeg version 6.1.1-3ubuntu5 with build
        var output = "ffmpeg version 6.1.1-3ubuntu5 Copyright (c) 2000-2023 the FFmpeg developers";
        var version = FFmpegLocator.ParseVersion(output);
        if (version.Major == 6 && version.Minor == 1 && version.Patch == 1 && version.Build == 5)
        {
            Console.WriteLine("[PASS] TestParseVersion_WithBuild: parsed 6.1.1 with build=5");
        }
        else
        {
            Console.WriteLine($"[FAIL] TestParseVersion_WithBuild: expected Major=6 Minor=1 Patch=1 Build=5, got Major={version.Major} Minor={version.Minor} Patch={version.Patch} Build={version.Build}");
        }
    }

    private static void TestParseVersion_GarbageInput()
    {
        // Garbage input should throw
        try
        {
            var output = "some random garbage text";
            FFmpegLocator.ParseVersion(output);
            Console.WriteLine("[FAIL] TestParseVersion_GarbageInput: expected InvalidOperationException was not thrown");
        }
        catch (InvalidOperationException)
        {
            Console.WriteLine("[PASS] TestParseVersion_GarbageInput: InvalidOperationException thrown for garbage input");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[FAIL] TestParseVersion_GarbageInput: expected InvalidOperationException, got {ex.GetType().Name}: {ex.Message}");
        }
    }

    private sealed class CapturingLogger : ILogger
    {
        public List<LogEntry> Entries { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            var properties = state as IEnumerable<KeyValuePair<string, object?>>;
            Entries.Add(new LogEntry(logLevel,
                properties?.ToDictionary(pair => pair.Key, pair => pair.Value) ?? new Dictionary<string, object?>()));
        }
    }

    private sealed record LogEntry(LogLevel Level, IReadOnlyDictionary<string, object?> Properties);
}
