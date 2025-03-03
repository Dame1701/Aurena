// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace MusicPlayer.Core.Events;

public sealed record TrackPlaybackFinishedEvent(Guid TrackId) : AppEvent;