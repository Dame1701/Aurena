// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Models;
using MessagePack;

namespace Aurena.Core.Events;

[MessagePackObject(true)]
public sealed record MediaEngineTrackChangedEvent(TrackCollection TrackCollection, int NewTrackIndex) : AppEvent;