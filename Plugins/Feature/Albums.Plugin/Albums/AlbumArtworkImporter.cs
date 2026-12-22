// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.MediaLibrary;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Albums;

// Copies a picture the user chose into the album's artwork slot in its media pool.
internal sealed class AlbumArtworkImporter(IMediaPoolService mediaPoolService)
{
    // False when there is nothing to import into (the pool is gone) or the copy could not be done -- a
    // read-only pool or a source that vanished -- so the caller leaves the tile as it was.
    internal async Task<bool> ImportAsync(Models.AlbumSnapshot album, string sourcePath)
    {
        if (mediaPoolService.GetById(album.MediaPoolId) is not { } pool)
        {
            return false;
        }

        try
        {
            Directory.CreateDirectory(Path.Combine(pool.RootPath, FileTypes.ArtworkStoreName));
            var destination = FileTypes.GetArtworkStorePath(pool.RootPath, album.Id);
            await Task.Run(() => File.Copy(sourcePath, destination, true));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
