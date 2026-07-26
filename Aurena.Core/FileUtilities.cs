// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Diagnostics;
using System.Text;

namespace Aurena.Core;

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
        => Path.IsPathRooted(path) ? path : Path.Combine(rootPath, path);

    public static string ToRelativePath(string rootPath, string path)
        => Path.IsPathRooted(path) ? Path.GetRelativePath(rootPath, path) : path;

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

    /// <summary>
    ///     Whether a file written into <paramref name="directoryPath" /> would actually land, tested by writing
    ///     and deleting a probe file rather than inspecting permissions.
    ///     <para>
    ///         The probe is deliberate: a read-only mount, an exhausted disk, a directory owned by another user
    ///         and a stale network share all fail differently (and report their permissions differently) per
    ///         platform and filesystem, whereas the only claim a caller actually cares about is "a file written
    ///         here will land". A byte is written, not just a handle opened, because a full disk commonly lets
    ///         the create succeed and fails at the first write.
    ///     </para>
    ///     <para>
    ///         Any failure means "not writable" — the question is empirical, so an unexpected exception is a
    ///         no rather than something to propagate to a caller that only asked whether it could write.
    ///     </para>
    /// </summary>
    public static bool IsDirectoryWritable(string directoryPath)
    {
        if (string.IsNullOrWhiteSpace(directoryPath) || !Directory.Exists(directoryPath))
        {
            return false;
        }

        // Dot-prefixed and GUID-suffixed: hidden on Unix, and it cannot collide with a real file or with
        // another probe running concurrently.
        var probePath = Path.Combine(directoryPath, $".aurena-write-probe-{Guid.NewGuid():N}");

        try
        {
            using (var stream = new FileStream(probePath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.WriteByte(0);
            }

            return true;
        }
        catch (Exception)
        {
            return false;
        }
        finally
        {
            // The probe must not survive its own answer, including when the write half failed part-way.
            try
            {
                File.Delete(probePath);
            }
            catch (Exception)
            {
                // A probe file we cannot remove is litter, not a reason to claim the directory is unwritable.
            }
        }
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