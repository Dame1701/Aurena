// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;
using Aurena.Core.TypedIds;

namespace Album.Plugin.Events;

// Carries the album's id, not the live aggregate: the handler re-hydrates the authoritative album from the
// repository by id (AlbumTagWriter reads only the id, then loads the DB record separately). Keeps this
// command deeply immutable — no live TrackCollection escapes onto the bus.
internal sealed record SaveTrackTagsRequestedEvent(
    AlbumId AlbumId,
    string NewCollectionName,
    string NewCollectionArtist,
    uint NewCollectionYear,
    IReadOnlyList<TrackTagUpdate> TrackUpdates) : AppEvent, IDomainEvent, IAppCommand;

internal sealed record TrackTagUpdate(string FilePath, string TrackName, int TrackIndex);