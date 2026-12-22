// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;
using Aurena.Core;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Albums;

/// <summary>
///     Everything on disk an album owns: its track files wherever they sit (a multi-disc album spans
///     sub-folders), the sidecar written beside each of them, the album's own sidecar and cover, and the
///     artwork cached under the pool root. What the delete hands <see cref="IFolderContentRemover" /> as
///     "ours" — anything else in the folder belongs to someone else and survives the delete.
/// </summary>
internal static class AlbumFileInventory
{
    public static IReadOnlyList<string> OwnedPaths(Models.Album album, IMediaPoolService mediaPoolService)
    {
        var paths = new List<string>();

        foreach (var track in album.Tracks)
        {
            var trackPath = mediaPoolService.Resolve(track.MediaPoolId, track.FilePath);
            paths.Add(trackPath);
            paths.Add(SidecarPaths.ForTrack(trackPath));
        }

        var albumDirectory = mediaPoolService.Resolve(album.MediaPoolId, album.DirectoryPath);
        paths.Add(SidecarPaths.ForAlbum(albumDirectory));
        paths.Add(FileTypes.CreateArtworkFilename(albumDirectory));

        // The cover the grid actually draws lives in the pool's artwork store, not the album's folder —
        // outside anything a folder delete would reach, so it has to be named explicitly or it is orphaned
        // there for good.
        if (mediaPoolService.GetById(album.MediaPoolId) is { } pool)
        {
            paths.Add(FileTypes.GetArtworkStorePath(pool.RootPath, album.Id));
        }

        return paths;
    }
}
