// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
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

    /// <summary>
    ///     Serves a request for one album's art: re-announces what it has, or fetches it if it has none (or
    ///     <paramref name="replaceExisting" /> asks for a fresh one). Announces the album when art is in place.
    /// </summary>
    Task ProvideArtworkAsync(AlbumId albumId, bool replaceExisting);
}