// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

public sealed record MediaPlayerStateChangedEvent(PlayerState State) : AppEvent, IIntegrationEvent;