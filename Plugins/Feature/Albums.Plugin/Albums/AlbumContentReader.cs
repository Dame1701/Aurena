// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Repository;
using Aurena.Core;
using Aurena.Core.MediaLibrary;
using Microsoft.Extensions.DependencyInjection;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Albums;

// Reads what an album holds from storage, for the grid tiles that only carry a track-less snapshot: the album
// with its tracks, and what its folder holds that the album does not own.
internal sealed class AlbumContentReader(
    IServiceScopeFactory scopeFactory, IFolderContentRemover folderContentRemover, IMediaPoolService mediaPoolService)
{
    // Null when the album has been deleted since the snapshot was taken.
    internal async Task<Models.Album?> LoadAsync(Aurena.Core.TypedIds.AlbumId id)
    {
        using var scope = scopeFactory.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IAlbumReader>().GetAlbumByIdReadOnlyAsync(id);
    }

    // What the album's folder holds that the album does not own, for the delete confirmation to warn about.
    internal async Task<FolderContentReport> InspectFolderAsync(Models.AlbumSnapshot snapshot)
    {
        if (await LoadAsync(snapshot.Id) is not { } album)
        {
            return FolderContentReport.Empty;
        }

        return await folderContentRemover.InspectAsync(
            mediaPoolService.Resolve(snapshot.MediaPoolId, snapshot.DirectoryPath),
            AlbumFileInventory.OwnedPaths(album, mediaPoolService));
    }
}
