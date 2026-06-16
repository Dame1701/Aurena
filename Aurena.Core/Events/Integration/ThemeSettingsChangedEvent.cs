// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------


namespace Aurena.Core.Events;

public sealed record ThemeSettingsChangedEvent(
    string Mode,
    string AccentSource,
    string? CustomAccentColour) : AppEvent, IIntegrationEvent;