// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Jukebox;
using MessagePack;

namespace Audora.Core.Events;

[MessagePackObject(true)]
public sealed record JukeboxQueueChangedEvent(JukeboxState State) : AppEvent;
