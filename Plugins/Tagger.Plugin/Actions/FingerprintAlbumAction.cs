// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;
using Audora.UI;
using Tagger.Plugin.Settings;
using Tagger.Plugin.UI;

namespace Tagger.Plugin.Actions;

public class FingerprintAlbumAction(
    TaggerViewModel taggerViewModel,
    IMediaPoolService mediaPoolService,
    TaggerSettings settings) : IAlbumContextAction
{
    public string Label => "Fingerprint & Tag Album";

    public bool CanExecute(AlbumContextInfo album) => !string.IsNullOrEmpty(settings.AcoustIdApiKey);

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
            return;

        taggerViewModel.StartAlbumScan(albumPath, album.Id);
    }
}
