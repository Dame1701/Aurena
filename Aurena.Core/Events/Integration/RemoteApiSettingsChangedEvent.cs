// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------


namespace Aurena.Core.Events;

public sealed record RemoteApiSettingsChangedEvent(
    bool Enabled,
    int Port,
    bool HttpsEnabled = false,
    string? CertificatePath = null,
    string? CertificatePassword = null) : AppEvent, IIntegrationEvent;