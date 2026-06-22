// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;
using Aurena.Core.Models;

namespace Aurena.Core.MessageBus;

/// <summary>
///     The single entry point for announcing a track change / collection play. It freezes the (possibly
///     mutable) live collection into an immutable <see cref="TrackCollectionSnapshot" /> and publishes the
///     <see cref="MediaEngineTrackChangedEvent" />. Routing every publisher through here makes the freeze
///     impossible to forget — and the event's payload type already forbids handing it a live aggregate.
/// </summary>
public static class PlaybackPublishExtensions
{
    public static void PublishTrackChange(this IMemoryMessageBus bus, TrackCollection collection, int trackIndex)
        => bus.Publish(new MediaEngineTrackChangedEvent(TrackCollectionSnapshot.From(collection), trackIndex));
}
