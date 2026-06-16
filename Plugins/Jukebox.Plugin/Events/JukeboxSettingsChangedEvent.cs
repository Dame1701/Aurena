// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;

namespace Jukebox.Plugin.Events;

internal sealed record JukeboxSettingsChangedEvent(bool CooldownEnabled, int CooldownDurationSeconds) : AppEvent, IDomainEvent;