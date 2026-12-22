// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio.Playback;
using Aurena.Core.Events;
using Aurena.Core.Models;
using Aurena.Core.Playback;

namespace Aurena.Tests.Services;

// Pins the "Up Next" queue's state machine: drain the explicitly queued tracks, then resume the active
// collection exactly where it would have been had the queue never existed. Drives the service through the same
// peek → commit → peek protocol the audio service uses, with a real inner navigator (Linear / Shuffle) so the
// context-resume and "inner untouched while draining" properties are exercised end to end.
public sealed class PlayQueueServiceTests
{
    private readonly SyncBus _bus = new();

    private PlayQueueService NewQueue() => new(_bus);

    private static TrackCollectionSnapshot Collection(int count, string name = "C")
    {
        var tracks = Enumerable.Range(0, count).Select(i => SharedTestData.Track(index: i, name: $"{name}{i}")).ToList();
        return TrackCollectionSnapshot.From(new TrackCollection
        {
            CollectionId = Guid.NewGuid(),
            Name = name,
            OrderedTracks = tracks
        });
    }

    private static PlaybackCursor Cursor(TrackCollectionSnapshot collection, int index)
        => new(collection.OrderedTracks, index, collection);

    // ── Reordering ───────────────────────────────────────────────────────────

    [Fact]
    public void Move_PlacesTheEntryBeforeItsTarget()
    {
        // Arrange — three queued tracks, head first.
        var c = Collection(3);
        var queue = NewQueue();
        queue.Enqueue(c, 0, QueuePosition.End);
        queue.Enqueue(c, 1, QueuePosition.End);
        queue.Enqueue(c, 2, QueuePosition.End);
        var ids = queue.CurrentEntries.Select(entry => entry.EntryId).ToList();

        // Act — drag the last entry onto the top half of the first.
        queue.Move(ids[2], ids[0], true);

        // Assert
        Assert.Equal([ids[2], ids[0], ids[1]], queue.CurrentEntries.Select(entry => entry.EntryId));
    }

    [Fact]
    public void Move_DownwardsInsertAfter_AccountsForTheGapTheEntryLeaves()
    {
        // Arrange
        var c = Collection(3);
        var queue = NewQueue();
        queue.Enqueue(c, 0, QueuePosition.End);
        queue.Enqueue(c, 1, QueuePosition.End);
        queue.Enqueue(c, 2, QueuePosition.End);
        var ids = queue.CurrentEntries.Select(entry => entry.EntryId).ToList();

        // Act — drag the head onto the bottom half of the second. Taking the target's index as the
        // destination would land it last, because removing the head shifts everything up one.
        queue.Move(ids[0], ids[1], false);

        // Assert
        Assert.Equal([ids[1], ids[0], ids[2]], queue.CurrentEntries.Select(entry => entry.EntryId));
    }

    [Fact]
    public void Move_AnnouncesTheNewOrder()
    {
        // Arrange
        var c = Collection(2);
        var queue = NewQueue();
        queue.Enqueue(c, 0, QueuePosition.End);
        queue.Enqueue(c, 1, QueuePosition.End);
        var ids = queue.CurrentEntries.Select(entry => entry.EntryId).ToList();
        var announced = new List<PlayQueueChangedEvent>();
        _bus.Subscribe<PlayQueueChangedEvent>(announced.Add);

        // Act
        queue.Move(ids[1], ids[0], true);

        // Assert — the panel and the persister both learn the queue changed, with the order applied.
        var last = Assert.Single(announced);
        Assert.Equal([ids[1], ids[0]], last.Entries.Select(entry => entry.EntryId));
    }

    [Fact]
    public void Move_WithAnEntryThatHasAlreadyDrained_IsIgnored()
    {
        // Arrange — a stale drag from a panel that has not caught up with the queue.
        var c = Collection(2);
        var queue = NewQueue();
        queue.Enqueue(c, 0, QueuePosition.End);
        queue.Enqueue(c, 1, QueuePosition.End);
        var ids = queue.CurrentEntries.Select(entry => entry.EntryId).ToList();
        var announced = 0;
        _bus.Subscribe<PlayQueueChangedEvent>(_ => announced++);

        // Act
        queue.Move(Guid.NewGuid(), ids[0], true);
        queue.Move(ids[0], Guid.NewGuid(), true);

        // Assert
        Assert.Equal(0, announced);
        Assert.Equal(ids, queue.CurrentEntries.Select(entry => entry.EntryId));
    }

    [Fact]
    public void Move_ToWhereTheEntryAlreadySits_AnnouncesNothing()
    {
        // Arrange
        var c = Collection(2);
        var queue = NewQueue();
        queue.Enqueue(c, 0, QueuePosition.End);
        queue.Enqueue(c, 1, QueuePosition.End);
        var ids = queue.CurrentEntries.Select(entry => entry.EntryId).ToList();
        var announced = 0;
        _bus.Subscribe<PlayQueueChangedEvent>(_ => announced++);

        // Act — the head is already immediately before the second entry.
        queue.Move(ids[0], ids[1], true);

        // Assert
        Assert.Equal(0, announced);
        Assert.Equal(ids, queue.CurrentEntries.Select(entry => entry.EntryId));
    }

    // ── Passthrough ──────────────────────────────────────────────────────────

    [Fact]
    public void EmptyQueue_NoContext_DelegatesToInner()
    {
        // Arrange — no entries, no frozen context: the golden invariant.
        var c = Collection(3);
        var linear = new LinearNavigator
        {
            Loop = true
        };
        var queue = NewQueue();

        // Act — the inner navigator's own next (index 1 from 0) comes straight through, carrying no collection.
        var next = queue.PeekNext(linear, Cursor(c, 0));

        // Assert
        Assert.False(queue.HasEntries);
        Assert.Equal(1, next!.Value.Index);
        Assert.Null(next.Value.Collection);
    }

    // ── Drain then resume the frozen context ─────────────────────────────────

    [Fact]
    public void Drain_SameCollection_ResumesContextAtItsNaturalNextTrack()
    {
        // Arrange — playing C[0]; "Play Next" the far track C[2]. Draining C[2] must resume the CONTEXT's
        // natural next (C[1], what would have followed C[0]) — not C[2]'s neighbour — proving the context
        // stays frozen at index 0 across the queue rather than tracking the queued track.
        var c = Collection(3);
        var linear = new LinearNavigator
        {
            Loop = true
        };
        var queue = NewQueue();
        queue.Enqueue(c, 2, QueuePosition.Next);

        // Peek the head (freezes context at the currently-playing C[0]) and commit it — now playing C[2].
        var head = queue.PeekNext(linear, Cursor(c, 0));
        Assert.Equal(2, head!.Value.Index);
        Assert.Equal(c.CollectionId, head.Value.Collection!.CollectionId);
        queue.OnAdvanced(linear, Cursor(c, 0));
        Assert.False(queue.HasEntries);

        // Act — the resume peek is taken while "playing C[2]" (cursor index 2), but resolves from the frozen
        // context at index 0.
        var resume = queue.PeekNext(linear, Cursor(c, 2));

        // Assert — resumes at C[1], carrying the context collection so the commit lands back on it.
        Assert.Equal(1, resume!.Value.Index);
        Assert.Equal(c.CollectionId, resume.Value.Collection!.CollectionId);

        // Commit the resume: context is consumed, so the queue is now fully transparent again.
        queue.OnAdvanced(linear, Cursor(c, 2));
        var after = queue.PeekNext(linear, Cursor(c, 1));
        Assert.Equal(2, after!.Value.Index);
        Assert.Null(after.Value.Collection);
    }

    [Fact]
    public void Drain_CrossCollection_PlaysQueuedThenSwitchesBackToContext()
    {
        // Arrange — playing C[0]; queue a track from a DIFFERENT collection D. The head plays from D, then the
        // context resumes to C — the resumed selection must carry C so the advance switches collection back.
        var c = Collection(3);
        var d = Collection(4, "D");
        var linear = new LinearNavigator
        {
            Loop = true
        };
        var queue = NewQueue();
        queue.Enqueue(d, 2, QueuePosition.Next);

        // Head is D[2].
        var head = queue.PeekNext(linear, Cursor(c, 0));
        Assert.Equal(2, head!.Value.Index);
        Assert.Equal(d.CollectionId, head.Value.Collection!.CollectionId);
        queue.OnAdvanced(linear, Cursor(c, 0)); // now playing D[2]

        // Act — resume from the frozen C context while "playing" D[2].
        var resume = queue.PeekNext(linear, Cursor(d, 2));

        // Assert — C[1], carrying C, so the commit gaplessly switches the collection back.
        Assert.Equal(1, resume!.Value.Index);
        Assert.Equal(c.CollectionId, resume.Value.Collection!.CollectionId);
    }

    [Fact]
    public void MultipleEntries_DrainInOrder_ThenResumeContext()
    {
        // Arrange — playing C[0]; add C[1] then C[2] to the end. They drain head-first, then the context
        // resumes at its own natural next (C[1] after C[0]).
        var c = Collection(4);
        var linear = new LinearNavigator
        {
            Loop = true
        };
        var queue = NewQueue();
        queue.Enqueue(c, 1, QueuePosition.End);
        queue.Enqueue(c, 2, QueuePosition.End);

        // First head = C[1].
        Assert.Equal(1, queue.PeekNext(linear, Cursor(c, 0))!.Value.Index);
        queue.OnAdvanced(linear, Cursor(c, 0));

        // Second head = C[2].
        Assert.Equal(2, queue.PeekNext(linear, Cursor(c, 1))!.Value.Index);
        queue.OnAdvanced(linear, Cursor(c, 1));
        Assert.False(queue.HasEntries);

        // Drained: resume the context's natural next from the frozen index 0 → C[1].
        var resume = queue.PeekNext(linear, Cursor(c, 2));
        Assert.Equal(1, resume!.Value.Index);
        Assert.Equal(c.CollectionId, resume.Value.Collection!.CollectionId);
    }

    [Fact]
    public void Enqueue_Next_JumpsAheadOfExistingEnd()
    {
        // Arrange — an End entry (C[3]) already queued; a Next entry (C[1]) must play first.
        var c = Collection(4);
        var linear = new LinearNavigator
        {
            Loop = true
        };
        var queue = NewQueue();
        queue.Enqueue(c, 3, QueuePosition.End);
        queue.Enqueue(c, 1, QueuePosition.Next);

        // Act + Assert — the Next entry is the head.
        Assert.Equal(1, queue.PeekNext(linear, Cursor(c, 0))!.Value.Index);
        queue.OnAdvanced(linear, Cursor(c, 0));
        Assert.Equal(3, queue.PeekNext(linear, Cursor(c, 1))!.Value.Index);
    }

    // ── The inner navigator is untouched while the queue drains ──────────────

    [Fact]
    public void Draining_DoesNotAdvanceInnerNavigator_ThenResumeAdvancesItOnce()
    {
        // Arrange — the whole point of the frozen context: however many tracks the queue plays, the inner
        // navigator's position moves exactly once (over the single resumed track), so its state (Shuffle's
        // heard-history) is preserved across the queue instead of being wound forward per queued track.
        var c = Collection(5);
        var inner = new RecordingNavigator();
        var queue = NewQueue();
        queue.Enqueue(c, 3, QueuePosition.End);
        queue.Enqueue(c, 4, QueuePosition.End);

        // Act — drain both entries.
        queue.PeekNext(inner, Cursor(c, 0));
        queue.OnAdvanced(inner, Cursor(c, 0));
        queue.PeekNext(inner, Cursor(c, 3));
        queue.OnAdvanced(inner, Cursor(c, 3));

        // Assert — inner never advanced while draining.
        Assert.Equal(0, inner.OnAdvancedCalls);

        // Resume peek + commit: inner is consulted once and advanced once.
        queue.PeekNext(inner, Cursor(c, 4));
        queue.OnAdvanced(inner, Cursor(c, 4));
        Assert.Equal(1, inner.OnAdvancedCalls);
    }

    [Fact]
    public void Shuffle_HistoryPreservedAcrossQueue_ResumesToWhatShuffleWouldHavePlayed()
    {
        // Arrange — establish what Shuffle would play next from C[0] with no queue at all.
        var c = Collection(6);
        var reference = new ShuffleNavigator(new Random(4242))
        {
            Loop = true
        };
        var expected = NewQueue().PeekNext(reference, Cursor(c, 0));
        Assert.NotNull(expected);

        // A second, identically-seeded shuffle driven through a queue instead: same collection, same context.
        var shuffle = new ShuffleNavigator(new Random(4242))
        {
            Loop = true
        };
        var queue = NewQueue();
        queue.Enqueue(c, 5, QueuePosition.Next);

        // Drain the queued track — the head path never touches the shuffle navigator.
        queue.PeekNext(shuffle, Cursor(c, 0));
        queue.OnAdvanced(shuffle, Cursor(c, 0));

        // Act — resume from the frozen context.
        var resume = queue.PeekNext(shuffle, Cursor(c, 5));

        // Assert — the resume is exactly what Shuffle would have played next, so the queue left its order and
        // heard-history untouched, carrying the context collection to switch back.
        Assert.Equal(expected!.Value.Index, resume!.Value.Index);
        Assert.Equal(c.CollectionId, resume.Value.Collection!.CollectionId);
    }

    // ── Panel state: snapshot, remove, clear ─────────────────────────────────

    [Fact]
    public void Enqueue_PublishesSnapshot_AndExposesCurrentEntries()
    {
        // Arrange
        var c = Collection(4);
        var queue = NewQueue();

        // Act
        queue.Enqueue(c, 1, QueuePosition.End);
        queue.Enqueue(c, 3, QueuePosition.End);

        // Assert — CurrentEntries mirrors the queue head-first, with display fields resolved from the tracks.
        Assert.Collection(queue.CurrentEntries,
            e => Assert.Equal("C1", e.TrackName),
            e => Assert.Equal("C3", e.TrackName));
        Assert.Equal("C", queue.CurrentEntries[0].CollectionName);

        // The latest PlayQueueChangedEvent carries the same two entries.
        var latest = _bus.Published.OfType<PlayQueueChangedEvent>().Last();
        Assert.Equal(2, latest.Entries.Length);
    }

    [Fact]
    public void Remove_DropsEntryById_AndRepublishes()
    {
        // Arrange
        var c = Collection(4);
        var queue = NewQueue();
        queue.Enqueue(c, 1, QueuePosition.End);
        queue.Enqueue(c, 3, QueuePosition.End);
        var toRemove = queue.CurrentEntries[0].EntryId;

        // Act
        queue.Remove(toRemove);

        // Assert — only the second entry remains, and the change was announced.
        var entry = Assert.Single(queue.CurrentEntries);
        Assert.Equal("C3", entry.TrackName);
        Assert.Single(_bus.Published.OfType<PlayQueueChangedEvent>().Last().Entries);
    }

    [Fact]
    public void Remove_UnknownId_IsNoOp()
    {
        // Arrange
        var c = Collection(3);
        var queue = NewQueue();
        queue.Enqueue(c, 1, QueuePosition.End);
        _bus.Published.Clear();

        // Act — a stale click after the entry already drained.
        queue.Remove(Guid.NewGuid());

        // Assert — nothing removed, nothing republished.
        Assert.Single(queue.CurrentEntries);
        Assert.Empty(_bus.Published.OfType<PlayQueueChangedEvent>());
    }

    [Fact]
    public void Clear_EmptiesQueue_ButKeepsContextForResume()
    {
        // Arrange — playing C[0], two entries queued (context frozen on the first head peek).
        var c = Collection(4);
        var linear = new LinearNavigator
        {
            Loop = true
        };
        var queue = NewQueue();
        queue.Enqueue(c, 2, QueuePosition.End);
        queue.Enqueue(c, 3, QueuePosition.End);
        queue.PeekNext(linear, Cursor(c, 0)); // freezes context at index 0

        // Act
        queue.Clear();

        // Assert — queue emptied and announced, but the frozen context still resumes at C[0]'s natural next.
        Assert.Empty(queue.CurrentEntries);
        Assert.False(queue.HasEntries);
        Assert.Empty(_bus.Published.OfType<PlayQueueChangedEvent>().Last().Entries);

        var resume = queue.PeekNext(linear, Cursor(c, 3));
        Assert.Equal(1, resume!.Value.Index);
        Assert.Equal(c.CollectionId, resume.Value.Collection!.CollectionId);
    }

    [Fact]
    public void Draining_Head_RepublishesShrunkenSnapshot()
    {
        // Arrange
        var c = Collection(4);
        var linear = new LinearNavigator
        {
            Loop = true
        };
        var queue = NewQueue();
        queue.Enqueue(c, 1, QueuePosition.End);
        queue.Enqueue(c, 2, QueuePosition.End);

        // Act — play the head.
        queue.PeekNext(linear, Cursor(c, 0));
        queue.OnAdvanced(linear, Cursor(c, 0));

        // Assert — the panel snapshot shrank to the remaining entry and was announced.
        var entry = Assert.Single(queue.CurrentEntries);
        Assert.Equal("C2", entry.TrackName);
        Assert.Single(_bus.Published.OfType<PlayQueueChangedEvent>().Last().Entries);
    }

    // ── Persistence rows + restore ───────────────────────────────────────────

    [Fact]
    public void PersistRows_CarrySelfContainedTrackData()
    {
        // Arrange
        var c = Collection(3);
        var queue = NewQueue();
        queue.Enqueue(c, 2, QueuePosition.Next);

        // Assert — the persist row carries the queued track's own identity + playable data, not a bare
        // reference, so it can restore without re-hydrating the collection.
        var row = Assert.Single(queue.PersistRows);
        Assert.Equal("C2", row.TrackName);
        Assert.Equal(c.CollectionId, row.CollectionId);
        Assert.Equal(c.OrderedTracks[2].Id, row.TrackId);
        Assert.Equal(c.OrderedTracks[2].Duration.Ticks, row.DurationTicks);
    }

    [Fact]
    public void Restore_RepopulatesQueue_WithoutFreezingContextOrPlaying()
    {
        // Arrange — a one-track collection rebuilt from a persisted row (as the persister builds it).
        var restored = Collection(1, "R");
        var queue = NewQueue();

        // Act
        queue.Restore([(Guid.NewGuid(), restored, 0)]);

        // Assert — the entry is back and announced; nothing was frozen or played.
        var entry = Assert.Single(queue.CurrentEntries);
        Assert.Equal("R0", entry.TrackName);
        Assert.True(queue.HasEntries);
        Assert.Single(_bus.Published.OfType<PlayQueueChangedEvent>());
    }

    [Fact]
    public void Restore_ThenDrain_PlaysRestoredEntryThenResumesContext()
    {
        // Arrange — restore one entry, then simulate playback starting on a context collection C.
        var restored = Collection(1, "R");
        var context = Collection(3);
        var linear = new LinearNavigator
        {
            Loop = true
        };
        var queue = NewQueue();
        queue.Restore([(Guid.NewGuid(), restored, 0)]);

        // The restored entry is the head; peeking freezes context at C[0], committing plays it.
        var head = queue.PeekNext(linear, Cursor(context, 0));
        Assert.Equal(restored.CollectionId, head!.Value.Collection!.CollectionId);
        queue.OnAdvanced(linear, Cursor(context, 0));

        // Drained: the context resumes at its natural next.
        var resume = queue.PeekNext(linear, Cursor(restored, 0));
        Assert.Equal(1, resume!.Value.Index);
        Assert.Equal(context.CollectionId, resume.Value.Collection!.CollectionId);
    }

    // Records how often its commit callbacks fired, so a test can prove the queue leaves the inner navigator
    // untouched while draining. Peeks return null (the queue-head path never consults it).
    private sealed class RecordingNavigator : ITrackNavigator
    {
        public int OnAdvancedCalls { get; private set; }

        public NextTrackSelection? PeekNext(PlaybackCursor cursor) => null;

        public NextTrackSelection? PeekPrevious(PlaybackCursor cursor) => null;

        public bool HasPrevious(PlaybackCursor cursor) => false;

        public void OnAdvanced(PlaybackCursor cursor) => OnAdvancedCalls++;

        public void OnMovedBack(PlaybackCursor cursor)
        {
        }

        public void OnCollectionChanged(PlaybackCursor cursor)
        {
        }
    }
}