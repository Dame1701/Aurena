// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;

namespace Subsonic.Plugin.Events;

internal enum SubsonicServerState
{
    Stopped,
    Starting,
    Running,
    Failed
}

// Published by SubsonicHostedService as the server starts/stops/fails, consumed by the settings
// view-model to reflect live status. Domain event — published and consumed within this plugin.
internal sealed record SubsonicServerStateChangedEvent(
    SubsonicServerState State,
    string? ErrorMessage = null) : AppEvent, IDomainEvent;
