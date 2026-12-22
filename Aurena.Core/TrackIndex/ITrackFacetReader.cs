// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;

namespace Aurena.Core.TrackIndex;

// The read seam into the kernel facet read model. The kernel owns the DbContext; a consumer (the
// smart-playlist engine) never sees it. Instead it asks the reader for the facet sources — AsNoTracking
// IQueryables correlated by (SourceId, TrackId) — inside a kernel-owned scope, composes its predicate,
// sort and projection over them, and materializes before the scope closes. All four sources live in one
// context, so Rating (TrackRating) joins to the facet rows in a single SQL statement — the reason the
// index was promoted next to the rating store.
public interface ITrackFacetSources
{
    IQueryable<TrackFacetRow> Tracks { get; }

    IQueryable<TrackGenreRow> Genres { get; }

    IQueryable<TrackPlayHistoryRow> Plays { get; }

    IQueryable<TrackRating> Ratings { get; }
}

public interface ITrackFacetReader
{
    // Opens a kernel-owned read scope, hands the caller the facet sources, and returns whatever the
    // callback materializes. The IQueryables are only valid for the lifetime of the callback — compose and
    // await (ToListAsync/CountAsync) inside it.
    Task<T> ReadAsync<T>(
        Func<ITrackFacetSources, CancellationToken, Task<T>> query, CancellationToken cancellationToken = default);
}