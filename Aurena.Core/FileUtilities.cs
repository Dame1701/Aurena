// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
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

    // Opens the OS file manager with a single file highlighted/selected — the file-level counterpart to
    // OpenFolder (which only opens a directory). Each desktop needs its own gesture: Finder's reveal, Explorer's
    // /select, or the freedesktop D-Bus ShowItems that Dolphin/Nautilus/Nemo honour. When no highlight is
    // possible (a Linux box without that interface), it falls back to opening the containing folder so the user
    // still lands beside the file. The fiddly argument construction is factored into pure builders below.
    public static void RevealInFileManager(string filePath)
    {
        if (OperatingSystem.IsMacOS())
        {
            Process.Start("open", ["-R", filePath]);
            return;
        }

        if (OperatingSystem.IsWindows())
        {
            // explorer returns a non-zero exit code even when it succeeds, so its result is deliberately ignored.
            // The path is passed as a raw argument string (not ArgumentList) because explorer wants the /select
            // prefix unquoted with only the path quoted — see BuildWindowsSelectArguments.
            Process.Start("explorer.exe", BuildWindowsSelectArguments(filePath));
            return;
        }

        // Linux (and any other freedesktop desktop): ask the running file manager to show the item. If dbus-send
        // is absent the call throws synchronously, so fall back to opening the containing folder.
        try
        {
            Process.Start("dbus-send", BuildFreedesktopShowItemsArguments(filePath));
        }
        catch (Exception)
        {
            if (Path.GetDirectoryName(filePath) is { Length: > 0 } folder)
            {
                OpenFolder(folder);
            }
        }
    }

    // explorer.exe wants exactly `/select,"C:\dir\file"` — the /select, prefix must stay unquoted while the path
    // is quoted, which ArgumentList's whole-token quoting would break. Kept pure so the quoting is unit-testable.
    internal static string BuildWindowsSelectArguments(string filePath)
        => $"/select,\"{filePath}\"";

    // The dbus-send invocation of org.freedesktop.FileManager1.ShowItems: an array of file:// URIs plus an empty
    // startup id. Each element is a separate argument (ArgumentList-style), so no shell quoting is involved and a
    // path with spaces is safe once percent-encoded by ToFileUri.
    internal static IReadOnlyList<string> BuildFreedesktopShowItemsArguments(string filePath)
        =>
        [
            "--session",
            "--dest=org.freedesktop.FileManager1",
            "--type=method_call",
            "/org/freedesktop/FileManager1",
            "org.freedesktop.FileManager1.ShowItems",
            $"array:string:{ToFileUri(filePath)}",
            "string:"
        ];

    // A local file path as a file:// URI, percent-encoding characters (spaces, accents) that would otherwise
    // break the dbus argument. AbsoluteUri gives the canonical file:///… form.
    internal static string ToFileUri(string filePath)
        => new Uri(filePath).AbsoluteUri;

    // Media-pool path resolution lives here so the relative⇄absolute boundary has one
    // definition. A path already rooted is returned untouched, which makes both calls
    // idempotent and guards against accidental double-combine.
    //
    // Stored relative paths always use '/', whatever the OS, so a library database copied between
    // machines still resolves. Going back to absolute swaps '/' for the native separator, so a
    // stored path never leaves a mixed-separator result on Windows.
    public static string ToAbsolutePath(string rootPath, string path)
        => Path.IsPathRooted(path)
            ? path
            : Path.Combine(rootPath, path.Replace('/', Path.DirectorySeparatorChar));

    public static string ToRelativePath(string rootPath, string path)
        => Path.IsPathRooted(path)
            ? Path.GetRelativePath(rootPath, path).Replace(Path.DirectorySeparatorChar, '/')
            : path;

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