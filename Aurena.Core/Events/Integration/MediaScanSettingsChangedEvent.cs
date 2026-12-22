// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Configuration;

namespace Aurena.Core.Events;

// Broadcast when the user edits the Media Scan panel. Concrete cross-assembly subscribers — the host's
// MediaScanSettingsCoordinator (updates the live singleton the workflow engine's LoudnessGroupMeasurer
// reads) and SettingsPersistenceService (saves it) — so it is an integration event, a notification carrying
// only the chosen mode + manual value.
public sealed record MediaScanSettingsChangedEvent(
    MediaScanConcurrencyMode ConcurrencyMode,
    int ManualConcurrency) : AppEvent, IIntegrationEvent;