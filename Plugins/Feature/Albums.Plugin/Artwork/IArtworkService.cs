// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core.TypedIds;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Artwork;

internal interface IArtworkService
{
    /// <summary>
    ///     Fetches cover art for albums that have none. <paramref name="poolIds" /> scopes the sweep to those
    ///     pools; empty (or default) sweeps the whole library. Idempotent — it skips any album whose artwork
    ///     file already exists.
    /// </summary>
    Task RetrieveAllArtwork(ImmutableArray<MediaPoolId> poolIds, IProgress<ArtworkScanProgress>? progress = null,
        CancellationToken cancellationToken = default);

    Task<bool> GetArtwork(Models.Album album, CancellationToken cancellationToken = default);
}