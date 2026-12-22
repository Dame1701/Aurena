// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;

namespace RemoteWeb.Plugin.Events;

// Published by RemoteWebService whenever the server starts/stops (or fails to start), consumed by the
// settings view-model to reflect live status. Domain event — published and consumed within this plugin.
internal sealed record RemoteWebStateChangedEvent(bool Running, int Port, string? ErrorMessage = null)
    : AppEvent, IDomainEvent;