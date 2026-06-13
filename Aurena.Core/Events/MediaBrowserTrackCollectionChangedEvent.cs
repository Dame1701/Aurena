// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using MessagePack;

namespace Aurena.Core.Events;

[MessagePackObject(true)]
public sealed record MediaBrowserTrackCollectionChangedEvent(
    TrackCollection? TrackCollection,
    TrackId? InitialTrackId = null) : AppEvent;