// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;
using MessagePack;

namespace Audora.Core.Events;

[MessagePackObject(true)]
public sealed record SaveTrackTagsRequestedEvent(
    TrackCollection Collection,
    string NewCollectionName,
    string NewCollectionArtist,
    uint NewCollectionYear,
    IReadOnlyList<TrackTagUpdate> TrackUpdates) : AppEvent;

[MessagePackObject(true)]
public sealed record TrackTagUpdate(string FilePath, string TrackName, int TrackIndex);
