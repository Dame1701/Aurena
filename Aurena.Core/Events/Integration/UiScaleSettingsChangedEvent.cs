// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

// The user's UI zoom selection changed. Persisted into the shared "Theme" settings section under its own
// key, independent of ThemeSettingsChangedEvent/SkinSettingsChangedEvent so it never rewrites the others.
// Null means "follow the active skin's suggested scale". Applied at startup, so it takes effect next launch.
public sealed record UiScaleSettingsChangedEvent(
    double? UiScale) : AppEvent, IIntegrationEvent;