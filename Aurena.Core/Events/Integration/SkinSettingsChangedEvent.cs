// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------


namespace Aurena.Core.Events;

// The active skin selection changed. Persisted into the shared "Theme" settings section, independent
// of ThemeSettingsChangedEvent so a light/dark toggle never rewrites the skin name (and vice versa).
public sealed record SkinSettingsChangedEvent(
    string? SkinName) : AppEvent, IIntegrationEvent;
