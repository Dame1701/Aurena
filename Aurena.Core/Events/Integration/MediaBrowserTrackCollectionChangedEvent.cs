// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Models;
using Aurena.Core.TypedIds;

namespace Aurena.Core.Events;

public sealed record MediaBrowserTrackCollectionChangedEvent(
    TrackCollection? TrackCollection,
    TrackId? InitialTrackId = null) : AppEvent, IIntegrationEvent;