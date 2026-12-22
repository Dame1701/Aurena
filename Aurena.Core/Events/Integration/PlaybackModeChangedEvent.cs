// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;

namespace Aurena.Core.Events;

// Published by AudioPlayService whenever a play-mode axis changes, so the persistence layer can write the
// new Shuffle/Loop back to the settings file. Integration because SettingsPersistenceService names it
// concretely across the assembly boundary.
public sealed record PlaybackModeChangedEvent(bool Shuffle, LoopMode Loop) : AppEvent, IIntegrationEvent;