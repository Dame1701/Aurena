// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Data.Models;
using Album.Plugin.Settings;
using Album.Plugin.UI.MediaScan;
using Audora.UI;
using Material.Icons;

namespace Album.Plugin.Actions;

public class ScanAlbumAction(
    MediaScanViewModel mediaScanViewModel,
    IMediaPoolService mediaPoolService,
    MediaScanSettings settings) : IAlbumContextAction
{
    public string Label => "Fingerprint & Tag Album";
    public MaterialIconKind? IconKind => MaterialIconKind.Fingerprint;

    public bool CanExecute(AlbumContextInfo album)
    {
        return !string.IsNullOrWhiteSpace(settings.AcoustIdApiKey);
    }

    public void Execute(AlbumContextInfo album)
    {
        _ = ResolvePathAndStartAsync(album);
    }

    private async Task ResolvePathAndStartAsync(AlbumContextInfo album)
    {
        string albumPath;
        if (album.MediaPoolId.HasValue)
        {
            var pools = await mediaPoolService.GetAllAsync();
            var pool = pools.FirstOrDefault(p => p.Id == album.MediaPoolId.Value);
            albumPath = pool is not null
                ? Path.Combine(pool.RootPath, album.DirectoryPath)
                : album.DirectoryPath;
        }
        else
        {
            albumPath = album.DirectoryPath;
        }

        if (!Directory.Exists(albumPath))
        {
            return;
        }

        mediaScanViewModel.StartAlbumScan(albumPath, album.Id);
    }
}