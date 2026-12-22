// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;

namespace Albums.Plugin.Albums;

/// <summary>
///     What an album's folder owns on disk: its own files, and every sub-folder holding no audio (scans,
///     artwork). The scanner makes each folder with audio in it an album of its own, so a sub-folder holding
///     audio belongs to another album and moving or deleting this one leaves it where it is.
/// </summary>
internal static class AlbumFolder
{
    public static IEnumerable<string> OwnedFiles(string albumDirectory)
        => Directory.EnumerateFiles(albumDirectory)
            .Concat(OwnedSubFolders(albumDirectory)
                .SelectMany(folder => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)));

    /// <summary>Deletes what the album owns, then the folder itself once nothing else is left in it.</summary>
    public static void DeleteOwned(string albumDirectory)
    {
        foreach (var folder in OwnedSubFolders(albumDirectory).ToList())
        {
            Directory.Delete(folder, true);
        }

        foreach (var file in Directory.EnumerateFiles(albumDirectory).ToList())
        {
            File.Delete(file);
        }

        if (!Directory.EnumerateFileSystemEntries(albumDirectory).Any())
        {
            Directory.Delete(albumDirectory);
        }
    }

    private static IEnumerable<string> OwnedSubFolders(string albumDirectory)
        => Directory.EnumerateDirectories(albumDirectory).Where(folder => !HoldsAudio(folder));

    private static bool HoldsAudio(string folder)
        => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Any(FileTypes.IsMusicFile);
}
