// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

public sealed record SmtpSettingsChangedEvent(
    bool Enabled,
    string Host,
    int Port,
    string Username,
    string Password,
    string FromName,
    string FromAddress) : AppEvent, IIntegrationEvent;