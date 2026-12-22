// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Configuration;

namespace Aurena.Core.Events;

// Broadcast when the user edits the Loudness panel. Concrete cross-assembly subscribers — the audio
// layer's LoudnessGainCoordinator (applies it) and SettingsPersistenceService (saves it) — so it is an
// integration event, mirroring EqualiserSettingsChangedEvent.
public sealed record LoudnessSettingsChangedEvent(
    bool Enabled,
    LoudnessGainMode Mode,
    int PreAmpDb,
    bool PreventClipping,
    int FallbackGainDb) : AppEvent, IIntegrationEvent;