// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Events;
using Audora.Core.Models;

namespace Album.Plugin.Events;

internal sealed record SaveTrackTagsRequestedEvent(
    TrackCollection Collection,
    string NewCollectionName,
    string NewCollectionArtist,
    uint NewCollectionYear,
    IReadOnlyList<TrackTagUpdate> TrackUpdates) : AppEvent;

internal sealed record TrackTagUpdate(string FilePath, string TrackName, int TrackIndex);