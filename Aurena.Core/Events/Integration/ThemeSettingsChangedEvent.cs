// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

public sealed record ThemeSettingsChangedEvent(
    string Mode,
    string AccentSource,
    string? CustomAccentColour) : AppEvent, IIntegrationEvent;