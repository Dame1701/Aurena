// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Diagnostics;
using System.Text;

namespace Audora.Core;

public static class FileUtilities
{
    private static readonly string[] ReservedNames =
    [
        "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5",
        "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4",
        "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    ];

    public static void OpenFolder(string path)
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = path,
            UseShellExecute = true
        });
    }

    // Media-pool path resolution lives here so the relative⇄absolute boundary has one
    // definition. A path already rooted is returned untouched, which makes both calls
    // idempotent and guards against accidental double-combine.
    public static string ToAbsolutePath(string rootPath, string path)
    {
        return Path.IsPathRooted(path) ? path : Path.Combine(rootPath, path);
    }

    public static string ToRelativePath(string rootPath, string path)
    {
        return Path.IsPathRooted(path) ? Path.GetRelativePath(rootPath, path) : path;
    }

    public static string SanitizeFileName(string name, string fallback = "Unknown")
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return fallback;
        }

        var invalidChars = new HashSet<char>(Path.GetInvalidFileNameChars());
        foreach (var c in "\\/:*?\"<>|")
        {
            invalidChars.Add(c);
        }

        var sb = new StringBuilder(name.Length);
        foreach (var c in name)
        {
            sb.Append(invalidChars.Contains(c) ? '_' : c);
        }

        var result = sb.ToString().Trim(' ', '.');
        if (string.IsNullOrWhiteSpace(result))
        {
            return fallback;
        }

        var stem = result.Contains('.') ? result[..result.IndexOf('.')] : result;
        if (ReservedNames.Contains(stem.ToUpperInvariant()))
        {
            result = "_" + result;
        }

        return result;
    }

    public static string FormatTrackFileName(int index, string name, string extension)
    {
        var safeName = SanitizeFileName(name);
        var ext = extension.StartsWith('.') ? extension : $".{extension}";
        return $"{index:D2} - {safeName}{ext}";
    }

    public static string ResolveNameConflict(string name, Func<string, bool> exists)
    {
        if (!exists(name))
        {
            return name;
        }

        for (var i = 1; i < 1000; i++)
        {
            var candidate = $"{name}_{i}";
            if (!exists(candidate))
            {
                return candidate;
            }
        }

        return $"{name}_{Guid.NewGuid():N}";
    }
}
