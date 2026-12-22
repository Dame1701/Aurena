// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Albums.Plugin.Artwork.Sources;

// A vendor that finds art by searching for an album and artist name. Tries each spelling of the name in turn.
internal abstract class NameSearchCoverArtSource : ICoverArtSource
{
    public async Task<byte[]?> FindAsync(CoverArtQuery query, CancellationToken cancellationToken)
    {
        foreach (var (album, artist) in query.NameCandidates)
        {
            var image = await FindAsync(album, artist, cancellationToken);
            if (image is not null)
            {
                return image;
            }
        }

        return null;
    }

    protected abstract Task<byte[]?> FindAsync(string albumName, string artist, CancellationToken cancellationToken);
}
