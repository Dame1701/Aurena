// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

public sealed record TrackChangedEvent(int TrackIndex) : AppEvent, IIntegrationEvent;