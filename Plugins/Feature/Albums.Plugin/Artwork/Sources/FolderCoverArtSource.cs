// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core;

namespace Albums.Plugin.Artwork.Sources;

// The last resort: a cover image already sitting in the album's own folder (folder.jpg and friends).
internal sealed class FolderCoverArtSource : ICoverArtSource
{
    public async Task<byte[]?> FindAsync(CoverArtQuery query, CancellationToken cancellationToken)
    {
        var folderImage = FileTypes.CreateArtworkFilename(query.AlbumDirectory);
        return File.Exists(folderImage) ? await File.ReadAllBytesAsync(folderImage, cancellationToken) : null;
    }
}
