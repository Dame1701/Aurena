// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MessagePack;

namespace Aurena.Core.Events;

[MessagePackObject(true)]
public sealed record RemoteApiSettingsChangedEvent(
    bool Enabled,
    int Port,
    bool HttpsEnabled = false,
    string? CertificatePath = null,
    string? CertificatePassword = null) : AppEvent;