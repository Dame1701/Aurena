// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.MediaLibrary;

/// <summary>
///     The "don't scan this folder" convention, in one place. A directory that carries the marker file —
///     and its whole subtree — is skipped by the media library scan. This is pure mechanism: it names no
///     domain concept, so any plugin that stashes non-library files inside a media pool (downloaded podcast
///     episodes, a working cache, …) can opt those files out of the album scan without the scanner — or
///     another plugin — ever having to know what they are. Mirrors the Android <c>.nomedia</c> convention.
/// </summary>
public static class MediaScanExclusion
{
    // A dotfile so it stays out of the user's way in a file browser. Named for Aurena rather than reusing
    // Android's ".nomedia" so unrelated tools that add/remove that file can't silently flip our behaviour.
    public const string MarkerFileName = ".aurena-noscan";

    // Human-readable so a user who finds the file understands why it's there and doesn't delete it.
    private const string MarkerContent =
        "This folder is excluded from Aurena's media library scan. Delete this file to let Aurena scan it.";

    /// <summary>True if <paramref name="directory" /> carries the marker and should be skipped by the scan.</summary>
    public static bool IsExcluded(string directory)
        => File.Exists(Path.Combine(directory, MarkerFileName));

    /// <summary>
    ///     True if the folder at <paramref name="relativeDirectory" /> inside the pool rooted at
    ///     <paramref name="poolRootPath" /> is excluded. An empty relative path is the pool root itself, so the
    ///     root's own marker decides. For sweeps that enumerate the database rather than walking the disk, and so
    ///     must skip a stale entry the same way the file scan does.
    /// </summary>
    public static bool IsExcluded(string poolRootPath, string relativeDirectory)
        => IsExcluded(FileUtilities.ToAbsolutePath(poolRootPath, relativeDirectory));

    /// <summary>
    ///     Drops the marker into <paramref name="directory" /> if it isn't already there. Idempotent and
    ///     best-effort: an IO failure is swallowed, not thrown — the caller's real work (a download, a
    ///     relocation) must not fail just because the folder couldn't be marked; worst case the folder is
    ///     scanned until the marker lands.
    /// </summary>
    public static void EnsureMarker(string directory)
    {
        var path = Path.Combine(directory, MarkerFileName);
        try
        {
            if (!File.Exists(path))
            {
                File.WriteAllText(path, MarkerContent);
            }
        }
        catch (IOException)
        {
            // Best-effort — a folder that can't be marked stays scannable, which is a cosmetic issue, not a
            // failure of the caller's operation. Core has no logging seam here; the marker is a convenience.
        }
        catch (UnauthorizedAccessException)
        {
            // As above — a permissions failure on the marker must not surface to the caller.
        }
    }
}