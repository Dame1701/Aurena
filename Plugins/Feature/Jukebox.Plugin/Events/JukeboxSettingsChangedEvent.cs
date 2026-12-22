// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;

namespace Jukebox.Plugin.Events;

internal sealed record JukeboxSettingsChangedEvent(bool CooldownEnabled, int CooldownDurationSeconds) : AppEvent, IDomainEvent;