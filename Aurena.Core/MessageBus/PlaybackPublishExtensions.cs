// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;

namespace Aurena.Core.MessageBus;

/// <summary>
///     The single entry point for announcing a track change / collection play. It freezes the (possibly
///     mutable) live collection into an immutable <see cref="TrackCollectionSnapshot" /> and publishes the
///     <see cref="MediaEngineTrackChangedEvent" />. Routing every publisher through here makes the freeze
///     impossible to forget — and the event's payload type already forbids handing it a live aggregate.
/// </summary>
public static class PlaybackPublishExtensions
{
    /// <summary>
    ///     Announces "play this track of this collection". Published latest-wins: the event fully describes the
    ///     desired end state, so when the user switches tracks faster than a subscriber can load one, the
    ///     superseded requests are dropped rather than replayed — without it, a slow resolve makes the whole
    ///     backlog load in turn the moment it clears, and every held-up track is heard starting.
    /// </summary>
    public static void PublishTrackChange(this IMemoryMessageBus bus, TrackCollection collection, int trackIndex)
        => bus.PublishLatest(new MediaEngineTrackChangedEvent(TrackCollectionSnapshot.From(collection), trackIndex));

    /// <summary>
    ///     Announces that the already-playing collection's track set has changed in place (same identity,
    ///     different contents — e.g. a live filter change). Freezes the collection the same way as
    ///     <see cref="PublishTrackChange" /> and publishes a <see cref="PlayingCollectionRefreshedEvent" />.
    ///     A no-op for the audio service unless this collection is the one currently playing.
    /// </summary>
    public static void PublishCollectionRefresh(this IMemoryMessageBus bus, TrackCollection collection)
        => bus.Publish(new PlayingCollectionRefreshedEvent(TrackCollectionSnapshot.From(collection)));

    /// <summary>
    ///     Requests the media host open <paramref name="collection" /> in its detail view. Freezes it to a
    ///     <see cref="TrackCollectionSnapshot" /> so the live aggregate never crosses the bus; the host
    ///     re-hydrates the owning plugin's native collection before showing it. Plugins whose detail view
    ///     needs a richer snapshot (Playlists) publish the event with their own subtype instead of this.
    ///     <para>
    ///         Published latest-wins: the host's handler re-hydrates the owning plugin's native collection by
    ///         asking every registered track store in turn, so a burst of grid clicks would otherwise queue that
    ///         many rounds of DB lookups to open a view only the last one is wanted from.
    ///     </para>
    /// </summary>
    public static void PublishOpenCollection(
        this IMemoryMessageBus bus, TrackCollection collection, TrackId? focusTrackId = null, string? pluginName = null)
        => bus.PublishLatest(new OpenCollectionEvent(TrackCollectionSnapshot.From(collection), focusTrackId, pluginName));

    /// <summary>
    ///     Announces a remote/assistant "browse to this collection": the two integration events always emitted
    ///     together — <see cref="MediaBrowserTrackCollectionChangedEvent" /> (detail view-models live-update
    ///     their track list) and <see cref="MediaBrowserViewChangedEvent" /> (the host switches into the Tracks
    ///     view, gated on the selected tab owning the collection). Freezes the live collection once so neither
    ///     event carries a live aggregate; the host re-hydrates the owning plugin's native collection to show it.
    /// </summary>
    public static void PublishBrowse(this IMemoryMessageBus bus, TrackCollection collection)
    {
        var snapshot = TrackCollectionSnapshot.From(collection);
        bus.PublishLatest(new MediaBrowserTrackCollectionChangedEvent(snapshot));
        bus.PublishLatest(new MediaBrowserViewChangedEvent(MediaBrowserViewType.Tracks, snapshot));
    }
}