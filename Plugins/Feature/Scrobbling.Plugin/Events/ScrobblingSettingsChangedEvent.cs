// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;

namespace Scrobbling.Plugin.Events;

// Published by the settings view-model when the user applies scrobbling settings; consumed by the plugin's
// own config-updater (to reconfigure the running services) and the host's generic settings persistence.
// Carries both services' state so a single apply keeps the live config and appsettings.json in step.
// Domain event — no concrete cross-assembly subscriber names it.
internal sealed record ScrobblingSettingsChangedEvent(
    bool ListenBrainzEnabled,
    string? ListenBrainzToken,
    string ListenBrainzApiRoot,
    bool LastFmEnabled,
    string? LastFmSessionKey,
    string? LastFmUsername) : AppEvent, IDomainEvent;