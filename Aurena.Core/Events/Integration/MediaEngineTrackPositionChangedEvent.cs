// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Core.Events;

public sealed record MediaEngineTrackPositionChangedEvent(TrackId TrackId, float Position, TimeSpan Duration)
    : AppEvent, IIntegrationEvent;