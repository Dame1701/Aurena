// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------


namespace Aurena.Core.Events;

public sealed record SmtpSettingsChangedEvent(
    bool Enabled,
    string Host,
    int Port,
    string Username,
    string Password,
    string FromName,
    string FromAddress) : AppEvent, IIntegrationEvent;