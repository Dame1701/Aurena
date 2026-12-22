// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;

namespace Subsonic.Plugin.Events;

// Published by the settings view-model when the user applies Subsonic-server settings; consumed by
// SubsonicHostedService (to restart the server) and the host's settings persistence. Domain event.
internal sealed record SubsonicServerSettingsChangedEvent(
    bool Enabled,
    int Port,
    string Username,
    string Password,
    string ApiKey,
    Guid StreamingProfileId) : AppEvent, IDomainEvent;