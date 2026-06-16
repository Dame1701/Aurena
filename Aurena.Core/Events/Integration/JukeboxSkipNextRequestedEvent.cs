// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------


namespace Aurena.Core.Events;

// Raised by the transport's Next button while in Jukebox mode: a manual request to skip the current
// jukebox track and play the next item in the queue. The jukebox owns the advance (its normal play
// path), so the transport stays decoupled from the plugin.
public sealed record JukeboxSkipNextRequestedEvent : AppEvent, IIntegrationEvent, IAppCommand;