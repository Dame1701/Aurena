// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Core.TrackIndex;

// The write seam into the track-facet read model. Track-owning plugins push conformed facts here when
// their data changes; the index never reads back into a plugin context. Keyed by (SourceId, TrackId)
// like ratings, so any source can contribute without owning a schema.
public interface ITrackIndex
{
    Task UpsertAsync(IReadOnlyList<TrackFacets> facets, CancellationToken cancellationToken = default);

    Task RemoveAsync(SourceId sourceId, IReadOnlyList<TrackId> trackIds, CancellationToken cancellationToken = default);

    // How many rows a source currently has in the index. A supplier uses this on startup to decide
    // whether it needs to back-fill a library that pre-dates the index (cheap COUNT, not a full read).
    Task<int> CountAsync(SourceId sourceId, CancellationToken cancellationToken = default);
}