// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.TypedIds;
using MessagePack;

namespace Aurena.Core.Events;

[MessagePackObject(true)]
public sealed record MediaEngineTrackPositionChangedEvent(TrackId TrackId, float Position, TimeSpan Duration)
    : AppEvent;