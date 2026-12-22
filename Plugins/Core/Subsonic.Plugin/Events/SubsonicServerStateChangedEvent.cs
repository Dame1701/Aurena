// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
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