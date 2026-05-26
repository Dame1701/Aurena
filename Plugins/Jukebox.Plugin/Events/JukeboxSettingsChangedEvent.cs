// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Events;
using MessagePack;

namespace Jukebox.Plugin.Events;

[MessagePackObject(true)]
public sealed record JukeboxSettingsChangedEvent(bool CooldownEnabled, int CooldownDurationSeconds) : AppEvent;
