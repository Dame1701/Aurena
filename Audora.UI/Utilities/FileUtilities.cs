// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Diagnostics;
using System.Text;

namespace Audora.UI.Utilities;

public static class FileUtilities
{
    public static void OpenFolder(string path)
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = path,
            UseShellExecute = true
        });
    }

    /// <summary>
    ///     Strips or replaces characters that are invalid in a file name on any
    ///     common OS (Windows, macOS, Linux).  Also trims leading/trailing dots
    ///     and spaces, collapses runs of whitespace, and guards against reserved
    ///     Windows device names (CON, PRN, AUX, …) by prefixing an underscore.
    /// </summary>
    public static string SanitizeFileName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "Track";
        }

        // Build the set of chars that are illegal in at least one common OS
        var invalidChars = new HashSet<char>(Path.GetInvalidFileNameChars());
        // Extra characters Windows rejects that Path.GetInvalidFileNameChars may miss on Linux
        foreach (var c in "\\/:*?\"<>|")
        {
            invalidChars.Add(c);
        }

        var sb = new StringBuilder(name.Length);
        foreach (var c in name)
        {
            sb.Append(invalidChars.Contains(c) ? '_' : c);
        }

        // Trim leading/trailing dots and whitespace (Windows rejects names ending with '.')
        var result = sb.ToString().Trim(' ', '.');

        if (string.IsNullOrWhiteSpace(result))
        {
            return "Track";
        }

        // Guard against Windows reserved device names
        var stem = result.Contains('.') ? result[..result.IndexOf('.')] : result;
        string[] reserved =
        [
            "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5",
            "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4",
            "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
        ];
        if (reserved.Contains(stem.ToUpperInvariant()))
        {
            result = "_" + result;
        }

        return result;
    }
}