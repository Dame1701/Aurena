// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Aurena.Core.Events;
using Aurena.Core.Models;
using Aurena.Core.Playback;
using Aurena.UI;
using Aurena.UI.Icons;
using Aurena.UI.TrackList;

namespace Aurena.Tests.UI;

// Pins the host-provided row context actions that feed the play queue: "Play Next" and "Add to Queue" each
// publish the enqueue command carrying the row's collection (frozen) and its authoritative index, at the right
// queue position — the seam that makes a right-click on any track list row queue that exact track.
public sealed class EnqueueTrackActionsTests
{
    private readonly SyncBus _bus = new();

    private static (TrackCollection Collection, ITrack Track) CollectionWithTrack(int index = 2)
    {
        var tracks = Enumerable.Range(0, 4).Select(i => SharedTestData.Track(index: i, name: $"t{i}")).ToList();
        var collection = new TrackCollection
        {
            CollectionId = Guid.NewGuid(),
            OrderedTracks = tracks
        };
        return (collection, tracks[index]);
    }

    [Fact]
    public void PlayNext_PublishesEnqueueAtFront_WithCollectionAndCarriedIndex()
    {
        // Arrange — the row at index 2, in its collection.
        var (collection, track) = CollectionWithTrack();
        var action = new PlayNextTrackAction(_bus);

        // Act
        action.Execute(new TrackActionContext(track, collection, 2));

        // Assert — one enqueue command: a snapshot of the collection, the carried index, position Next.
        var e = Assert.Single(_bus.Published.OfType<EnqueueTrackRequestedEvent>());
        Assert.Equal(collection.CollectionId, e.Collection.CollectionId);
        Assert.Equal(2, e.Index);
        Assert.Equal(QueuePosition.Next, e.Position);
        // Frozen to an immutable snapshot (the bus type the queue accepts), never the live aggregate.
        Assert.IsType<TrackCollectionSnapshot>(e.Collection);
    }

    [Fact]
    public void AddToQueue_PublishesEnqueueAtEnd()
    {
        // Arrange
        var (collection, track) = CollectionWithTrack(1);
        var action = new AddToQueueTrackAction(_bus);

        // Act
        action.Execute(new TrackActionContext(track, collection, 1));

        // Assert
        var e = Assert.Single(_bus.Published.OfType<EnqueueTrackRequestedEvent>());
        Assert.Equal(1, e.Index);
        Assert.Equal(QueuePosition.End, e.Position);
    }

    [Fact]
    public void BothActions_CanExecuteAnyTrack()
    {
        // Any track can be queued, including one not resident in a library store — the snapshot carries it.
        var (collection, track) = CollectionWithTrack();
        var context = new TrackActionContext(track, collection, 2);
        Assert.True(new PlayNextTrackAction(_bus).CanExecute(context));
        Assert.True(new AddToQueueTrackAction(_bus).CanExecute(context));
    }

    [Fact]
    public void Build_FiltersByCanExecute_AndCarriesContext()
    {
        // Arrange — one action accepts the row, one rejects it; the builder keeps only the accepted one and
        // hands it the exact (track, collection, index) the list passed.
        var (collection, track) = CollectionWithTrack();
        var accepting = new RecordingAction("Yes", true);
        var rejecting = new RecordingAction("No", false);
        var builder = new TrackContextActions([accepting, rejecting]);

        // Act
        var entries = builder.Build(track, collection, 2);

        // Assert — only the accepting action produced an entry.
        var entry = Assert.Single(entries);
        Assert.Equal("Yes", entry.Label);

        // Running the entry's command invokes the action with the carried context.
        entry.Command.Execute(null);
        Assert.Equal(2, accepting.LastContext!.Index);
        Assert.Equal(collection.CollectionId, accepting.LastContext.Collection.CollectionId);
        Assert.Equal(track.Id, accepting.LastContext.Track.Id);
    }

    [Fact]
    public void Build_OrdersEntriesByActionOrder_NotRegistrationOrder()
    {
        // Arrange — register out of display order; the builder must sort by each action's Order, so the menu
        // reads by frequency regardless of the (cross-assembly, non-deterministic) registration order.
        var (collection, track) = CollectionWithTrack();
        var last = new RecordingAction("Last", true, 100);
        var first = new RecordingAction("First", true, 10);
        var middle = new RecordingAction("Middle", true, 50);
        var builder = new TrackContextActions([last, middle, first]);

        // Act
        var labels = builder.Build(track, collection, 0).Select(e => e.Label).ToList();

        // Assert
        Assert.Equal(["First", "Middle", "Last"], labels);
    }

    private sealed class RecordingAction(string label, bool canExecute, int order = 0) : ITrackContextAction
    {
        public TrackActionContext? LastContext { get; private set; }

        public string Label => label;

        public IconDescriptor? IconKind => null;

        public int Order => order;

        public bool CanExecute(TrackActionContext context) => canExecute;

        public void Execute(TrackActionContext context) => LastContext = context;
    }
}