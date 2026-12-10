#nullable enable

using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace FFmpegFluent;

/// <summary>
/// Simple unit tests for ArgumentEscaper.
/// </summary>
public static class ArgumentEscaperTests
{
    public static void RunAll()
    {
        Console.WriteLine("Running ArgumentEscaperTests...");

        AssertEqual("video.mp4", ArgumentEscaper.EscapePath("video.mp4"), "Plain path is unchanged");

        var spacedPath = ArgumentEscaper.EscapePath("my video.mp4");
        AssertEqual("\"my video.mp4\"", spacedPath, "Path with spaces is quoted");

        var quotedPath = ArgumentEscaper.EscapePath("my 'single' \"double\" video.mp4");
        AssertEqual("\"my 'single' \\\"double\\\" video.mp4\"", quotedPath, "Path double quotes are backslash-escaped");

        AssertEqual("\"scale=1280\\\\:720\"", ArgumentEscaper.EscapeFilterGraph("scale=1280\\:720"),
            "Filter graph backslash is escaped");
        AssertEqual("\"drawtext=text=\\\"hello\\\"\"", ArgumentEscaper.EscapeFilterGraph("drawtext=text=\"hello\""),
            "Filter graph double quotes are escaped");
        AssertEqual("\"drawtext=text=\\'hello\\'\"", ArgumentEscaper.EscapeFilterGraph("drawtext=text='hello'"),
            "Filter graph single quotes are escaped");

        AssertThrowsArgumentException(() => ArgumentEscaper.EscapeArgument(null!),
            "Null argument is rejected");
        AssertThrowsArgumentException(() => ArgumentEscaper.EscapeArgument("   "),
            "Whitespace argument is rejected");

        var escapedArgument = ArgumentEscaper.EscapeArgument("value with spaces");
        AssertTrue(escapedArgument.Length > 0, "Escaped argument is non-empty");

        AssertArgvRoundTrip();

        Console.WriteLine("All ArgumentEscaperTests passed.");
    }

    /// <summary>
    /// Runs the escaped values through the real ProcessStartInfo.Arguments splitter (via printf)
    /// and checks that each value comes back as exactly one argv entry. Skipped on Windows.
    /// </summary>
    private static void AssertArgvRoundTrip()
    {
        if (OperatingSystem.IsWindows())
        {
            Console.WriteLine("Skipping argv round-trip test on Windows.");
            return;
        }

        var printfPath = new[] { "/usr/bin/printf", "/bin/printf" }.FirstOrDefault(System.IO.File.Exists);
        if (printfPath is null)
        {
            Console.WriteLine("Skipping argv round-trip test: printf not found.");
            return;
        }

        string[] argumentValues =
        {
            "my video.mp4",
            "it's a 'quoted' name.mp4",
            "say \"hi\".mp4",
            "tab\tseparated.mp4",
            "trailing\\",
            "dir with space\\",
            "\"\\\" mixed \\\\\"",
        };

        foreach (var value in argumentValues)
        {
            AssertRoundTrip(printfPath, value, ArgumentEscaper.EscapeArgument(value), "EscapeArgument");
        }

        // EscapePath rewrites backslashes to the platform separator on Unix, so paths here contain none.
        string[] pathValues =
        {
            "my video.mp4",
            "my 'single' \"double\" video.mp4",
            "it's.mp4",
            "tab\tpath.mp4",
        };

        foreach (var path in pathValues)
        {
            AssertRoundTrip(printfPath, path, ArgumentEscaper.EscapePath(path), "EscapePath");
        }
    }

    private static void AssertRoundTrip(string printfPath, string original, string escaped, string method)
    {
        using var process = new Process();
        process.StartInfo = new ProcessStartInfo
        {
            FileName = printfPath,
            // Format "%s\n" (printf expands the \n), then the escaped value. Each argv entry is printed on
            // its own line, so a value split into several entries produces extra output and fails the check.
            Arguments = "%s\\n " + escaped,
            UseShellExecute = false,
            RedirectStandardOutput = true,
        };

        process.Start();
        string stdout = process.StandardOutput.ReadToEnd();
        process.WaitForExit();

        AssertEqual(original + "\n", stdout,
            $"{method} survives the argv splitter as one entry (escaped form: {escaped})");
    }

    private static void AssertEqual(string expected, string actual, string message)
    {
        if (!string.Equals(expected, actual, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"{message}. Expected '{expected}', but received '{actual}'.");
        }
    }

    private static void AssertTrue(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static void AssertThrowsArgumentException(Action action, string message)
    {
        try
        {
            action();
        }
        catch (ArgumentException)
        {
            return;
        }

        throw new InvalidOperationException(message);
    }
}
