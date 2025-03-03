// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MessagePack;

namespace MusicPlayer.Core.Events;

[MessagePackObject(keyAsPropertyName: true)]
public sealed record TrackPositionChangedEvent(Guid TrackId, float Position, TimeSpan Duration) : AppEvent;