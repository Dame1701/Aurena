// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;
using MessagePack;

namespace Audora.Core.Events;

[MessagePackObject(true)]
public sealed record MediaEngineTrackChangedEvent(TrackCollection TrackCollection, int NewTrackIndex) : AppEvent;