// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Albums.Plugin.Artwork.Sources;

// The most exact source: when the album already carries a MusicBrainz release id (from its sidecar) or release-group
// id, the Cover Art Archive holds the front cover for that very release. Prefers the release over its group.
internal sealed class CoverArtArchiveCoverArtSource(CoverArtArchiveClient archive) : ICoverArtSource
{
    public async Task<byte[]?> FindAsync(CoverArtQuery query, CancellationToken cancellationToken)
    {
        if (query.MbReleaseId is not null &&
            await archive.GetReleaseFrontAsync(query.MbReleaseId, cancellationToken) is { } release)
        {
            return release;
        }

        return query.MbReleaseGroupId is null
            ? null
            : await archive.GetReleaseGroupFrontAsync(query.MbReleaseGroupId, cancellationToken);
    }
}
