// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------


namespace Aurena.Core.Events;

public enum SubsonicServerState
{
    Stopped,
    Starting,
    Running,
    Failed
}

public sealed record SubsonicServerStateChangedEvent(
    SubsonicServerState State,
    string? ErrorMessage = null) : AppEvent, IIntegrationEvent;