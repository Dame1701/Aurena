// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Jukebox;

namespace Aurena.Core.Events;

public sealed record JukeboxQueueChangedEvent(JukeboxState State) : AppEvent, IIntegrationEvent;