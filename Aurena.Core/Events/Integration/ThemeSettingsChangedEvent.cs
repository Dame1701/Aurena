// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

public sealed record ThemeSettingsChangedEvent(
    string Mode,
    string AccentSource,
    string? CustomAccentColour) : AppEvent, IIntegrationEvent;