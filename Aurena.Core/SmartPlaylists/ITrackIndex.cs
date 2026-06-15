// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.TypedIds;

namespace Aurena.Core.SmartPlaylists;

// The write seam into the track-facet read model. Track-owning plugins push conformed facts here when
// their data changes; the index never reads back into a plugin context. Keyed by (SourceId, TrackId)
// like ratings, so any source can contribute without owning a schema.
public interface ITrackIndex
{
    Task UpsertAsync(IReadOnlyList<TrackFacets> facets, CancellationToken cancellationToken = default);

    Task RemoveAsync(string sourceId, IReadOnlyList<TrackId> trackIds, CancellationToken cancellationToken = default);

    // How many rows a source currently has in the index. A supplier uses this on startup to decide
    // whether it needs to back-fill a library that pre-dates the index (cheap COUNT, not a full read).
    Task<int> CountAsync(string sourceId, CancellationToken cancellationToken = default);
}
