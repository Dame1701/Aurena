// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Jukebox;
using MessagePack;

namespace Aurena.Core.Events;

[MessagePackObject(true)]
public sealed record JukeboxQueueChangedEvent(JukeboxState State) : AppEvent;