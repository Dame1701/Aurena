// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;

namespace Assistant.Plugin.Events;

// Published by the settings view-model on Apply; consumed by the host's generic settings persistence (to
// write the section back to appsettings.json) and by AssistantAgentService (to apply the history size live).
// Both consumers are in this assembly or generic host wiring, so it stays a plugin-internal domain event.
internal sealed record AssistantSettingsChangedEvent(
    bool Enabled,
    string Endpoint,
    string Model,
    int TrackLimit,
    int HistoryTurns)
    : AppEvent, IDomainEvent;