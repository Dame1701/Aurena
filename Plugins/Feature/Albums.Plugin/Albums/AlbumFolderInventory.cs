// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Models;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Albums;

// Which folders an album's files can be in and which audio files are in them now -- the two questions a
// rescan asks of the disk before it reconciles the database.
internal static class AlbumFolderInventory
{
    // The album's own folder always, plus the folder each surviving track sits in -- a multi-disc album
    // spans sub-directories under its DirectoryPath, so the track folders are not redundant. Deriving the
    // list from the tracks *alone* left an album whose files had all been deleted, and which the previous
    // rescan had therefore pruned to nothing, with no folder left to walk: putting the files back and
    // rescanning did nothing at all, and the album could never recover.
    internal static List<string> FoldersToWalk(Models.Album album, string albumDirectory, MediaPool pool)
        => album.Tracks
            .Select(t => pool.ToAbsolute(Path.GetDirectoryName(t.FilePath)!))
            .Concat(string.IsNullOrWhiteSpace(albumDirectory) ? [] : [pool.ToAbsolute(albumDirectory)])
            .Distinct()
            .ToList();

    // Pool-relative paths of the audio files now sitting directly in those folders (artwork excluded).
    internal static HashSet<string> CurrentAudioFiles(IEnumerable<string> folders, MediaPool pool)
        => folders
            .Where(Directory.Exists)
            .SelectMany(Directory.GetFiles)
            .Where(f => FileTypes.IsSupportedFile(f) && !FileTypes.IsArtworkFile(f))
            .Select(pool.ToRelative)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
}
