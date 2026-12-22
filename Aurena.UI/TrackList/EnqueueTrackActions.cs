// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.Playback;
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;

namespace Aurena.UI.TrackList;

// The play queue's two row gestures, contributed host-side to every details track list. Each publishes the
// enqueue command carrying the row's collection (frozen to a snapshot) and its ITrack.Index — the exact
// position the queue plays and, on drain, the collection it switches to gaplessly. Any track can be queued
// (CanExecute is always true), including one not resident in a library store — the snapshot carries it.

// "Play Next" — jump the track to the front of the queue so it plays after the current track.
internal sealed class PlayNextTrackAction(IMemoryMessageBus messageBus) : ITrackContextAction
{
    public string Label => "Play Next";

    public IconDescriptor? IconKind => PackIconPhosphorIconsKind.SkipForward;

    public int Order => 10;

    public bool CanExecute(TrackActionContext context) => true;

    public void Execute(TrackActionContext context)
        => messageBus.Publish(new EnqueueTrackRequestedEvent(
            TrackCollectionSnapshot.From(context.Collection), context.Index, QueuePosition.Next));
}

// "Add to Queue" — append the track after everything already queued.
internal sealed class AddToQueueTrackAction(IMemoryMessageBus messageBus) : ITrackContextAction
{
    public string Label => "Add to Queue";

    public IconDescriptor? IconKind => PackIconPhosphorIconsKind.ListPlus;

    public int Order => 20;

    public bool CanExecute(TrackActionContext context) => true;

    public void Execute(TrackActionContext context)
        => messageBus.Publish(new EnqueueTrackRequestedEvent(
            TrackCollectionSnapshot.From(context.Collection), context.Index, QueuePosition.End));
}