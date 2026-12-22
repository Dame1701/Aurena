// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;

namespace RemoteWeb.Plugin.Events;

// Published by the settings view-model when the user applies remote-server settings; consumed by
// RemoteWebService (to restart the server) and the host's settings persistence. Domain event.
internal sealed record RemoteWebSettingsChangedEvent(
    bool Enabled,
    int Port,
    bool HttpsEnabled = false,
    string? CertificatePath = null,
    string? CertificatePassword = null) : AppEvent, IDomainEvent;