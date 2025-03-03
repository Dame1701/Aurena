// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace MusicPlayer.Core.Events;

public sealed record TrackPositionChangedEvent(Guid TrackId, float Position, TimeSpan Duration) : AppEvent;