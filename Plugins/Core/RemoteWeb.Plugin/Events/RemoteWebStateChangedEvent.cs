// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;

namespace RemoteWeb.Plugin.Events;

// Published by RemoteWebService whenever the server starts/stops (or fails to start), consumed by the
// settings view-model to reflect live status. Domain event — published and consumed within this plugin.
internal sealed record RemoteWebStateChangedEvent(bool Running, int Port, string? ErrorMessage = null)
    : AppEvent, IDomainEvent;
