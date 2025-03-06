// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.TypedIds;
using MessagePack;

namespace Audora.Core.Events;

[MessagePackObject(keyAsPropertyName: true)]
public sealed record MediaEngineTrackPositionChangedEvent(TrackId TrackId, float Position, TimeSpan Duration) : AppEvent;