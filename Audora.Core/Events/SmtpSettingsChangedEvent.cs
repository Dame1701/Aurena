// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MessagePack;

namespace Audora.Core.Events;

[MessagePackObject(true)]
public sealed record SmtpSettingsChangedEvent(
    bool Enabled,
    string Host,
    int Port,
    string Username,
    string Password,
    string FromName,
    string FromAddress) : AppEvent;
