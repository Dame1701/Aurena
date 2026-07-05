// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.TypedIds;

namespace Aurena.Core.Events;

public sealed record TrackRatingChangedEvent(SourceId SourceId, TrackId TrackId, int Rating) : AppEvent, IIntegrationEvent;