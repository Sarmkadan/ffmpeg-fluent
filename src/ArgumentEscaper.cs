using System;
using System.Runtime.InteropServices;
using System.Text;

namespace FFmpegFluent;

/// <summary>
/// Provides argument escaping and quoting for FFmpeg CLI arguments.
/// This class handles proper escaping of paths, filter graphs, and other arguments
/// to prevent command injection and ensure correct argument parsing. Quoting follows the Windows
/// command-line rules on every platform, because that is how <c>ProcessStartInfo.Arguments</c> is split.
/// </summary>
public static class ArgumentEscaper
{
    /// <summary>
    /// Escapes and quotes a file path for use in FFmpeg command line arguments.
    /// Handles spaces, special characters, and OS-specific path formats.
    /// </summary>
    /// <param name="path">The file path to escape.</param>
    /// <returns>The properly escaped and quoted path.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty or whitespace.</exception>
    public static string EscapePath(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        // Normalize path separators for consistency
        var normalizedPath = path.Replace('\\', Path.DirectorySeparatorChar);

        return EscapeForCommandLine(normalizedPath);
    }

    /// <summary>
    /// Escapes and double-quotes a filter graph string for use in FFmpeg's -filter_complex argument.
    /// Backslashes are doubled, literal single quotes use FFmpeg's close-quote/escaped-quote/reopen
    /// sequence, and colons in option values are backslash-escaped. Double quotes are escaped for
    /// the surrounding command-line quotes.
    /// </summary>
    /// <param name="filterGraph">The filter graph string to escape.</param>
    /// <returns>The properly escaped and quoted filter graph string.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="filterGraph"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="filterGraph"/> is empty or whitespace.</exception>
    public static string EscapeFilterGraph(string filterGraph)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filterGraph);

        // Filter graphs use FFmpeg escaping regardless of OS.
        var sb = new StringBuilder(filterGraph.Length + 10);

        foreach (char c in filterGraph)
        {
            switch (c)
            {
                case '\\':
                    sb.Append("\\\\");
                    break;
                case '"':
                    sb.Append("\\\"");
                    break;
                case '\'':
                    sb.Append("'\\''");
                    break;
                case ':':
                    sb.Append("\\:");
                    break;
                default:
                    sb.Append(c);
                    break;
            }
        }

        return $"\"{sb}\"";
    }

    /// <summary>
    /// Escapes and quotes a generic argument value (not a path or filter graph).
    /// Used for option values that may contain special characters.
    /// </summary>
    /// <param name="value">The argument value to escape.</param>
    /// <returns>The properly escaped and quoted argument value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="value"/> is empty or whitespace.</exception>
    public static string EscapeArgument(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);

        return EscapeForCommandLine(value);
    }

    /// <summary>
    /// Quotes a value using the Windows command-line rules (CommandLineToArgvW), applied on every platform.
    /// A value with no whitespace and no double quotes is returned unchanged. Otherwise it is wrapped in
    /// double quotes, each embedded double quote is preceded by a backslash, and every backslash that
    /// precedes a quote or the closing quote is doubled.
    /// </summary>
    private static string EscapeForCommandLine(string value)
    {
        // Rules:
        // 1. If the value contains whitespace (space, tab, ...), it must be quoted
        // 2. If the value contains double quotes, each quote must be escaped with a backslash
        // 3. Backslashes before a quote are treated as escape characters
        // 4. Backslashes at the end of a quoted value are doubled

        if (!value.Any(c => char.IsWhiteSpace(c)) && value.IndexOf('"') < 0)
        {
            return value;
        }

        var sb = new StringBuilder(value.Length + 2);
        sb.Append('"');

        // Backslashes are counted and written only once the following character is known.
        int backslashes = 0;
        foreach (char c in value)
        {
            switch (c)
            {
                case '\\':
                    backslashes++;
                    break;
                case '"':
                    // 2n backslashes escape themselves, plus one more that escapes the quote
                    sb.Append('\\', backslashes * 2 + 1);
                    sb.Append('"');
                    backslashes = 0;
                    break;
                default:
                    // Backslashes not followed by a quote are literal
                    sb.Append('\\', backslashes);
                    sb.Append(c);
                    backslashes = 0;
                    break;
            }
        }

        // Double trailing backslashes so they do not escape the closing quote
        sb.Append('\\', backslashes * 2);
        sb.Append('"');

        return sb.ToString();
    }
}
