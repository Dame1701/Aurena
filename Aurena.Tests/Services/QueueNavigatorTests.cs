// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Audio.Playback;
using Aurena.Core.Abstractions;
using Aurena.Core.Models;
using Aurena.Core.Playback;
using Aurena.Testing;

namespace Aurena.Tests.Services;

// Pins the play-queue decorator's golden invariant: while the backing queue is empty every navigator call
// passes straight through to the inner play-mode navigator, so playback is byte-identical to having no queue
// installed. The queue's own drain/context-resume state machine is pinned in PlayQueueServiceTests.
public sealed class QueueNavigatorTests
{
    private readonly SyncBus _bus = new();
    private readonly RecordingNavigator _inner = new();
    private readonly PlayQueueService _queue;

    public QueueNavigatorTests() => _queue = new PlayQueueService(_bus);

    private QueueNavigator CreateNavigator() => new(_queue, () => _inner);

    private static PlaybackCursor Cursor(int index = 0)
        => new([SharedTestData.Track(index: 0), SharedTestData.Track(index: 1)], index);

    [Fact]
    public void EmptyQueue_PeekNext_DelegatesToInner()
    {
        // Arrange — empty queue, inner offers its own next.
        var cursor = Cursor();
        var expected = new NextTrackSelection(cursor.OrderedTracks[1], 1);
        _inner.NextToReturn = expected;
        var navigator = CreateNavigator();

        // Act
        var result = navigator.PeekNext(cursor);

        // Assert — the inner navigator's selection is returned untouched.
        Assert.Equal(expected, result);
        Assert.Equal(1, _inner.PeekNextCalls);
    }

    [Fact]
    public void EmptyQueue_PeekPreviousAndHasPrevious_DelegateToInner()
    {
        // Arrange
        var cursor = Cursor(1);
        var expected = new NextTrackSelection(cursor.OrderedTracks[0], 0);
        _inner.PreviousToReturn = expected;
        _inner.HasPreviousToReturn = true;
        var navigator = CreateNavigator();

        // Act + Assert — previous always walks the inner navigator's history (the queue is forward-only).
        Assert.Equal(expected, navigator.PeekPrevious(cursor));
        Assert.True(navigator.HasPrevious(cursor));
        Assert.Equal(1, _inner.PeekPreviousCalls);
        Assert.Equal(1, _inner.HasPreviousCalls);
    }

    [Fact]
    public void EmptyQueue_CommitCallbacks_DelegateToInner()
    {
        // Arrange
        var cursor = Cursor();
        var navigator = CreateNavigator();

        // Act
        navigator.OnAdvanced(cursor);
        navigator.OnMovedBack(cursor);
        navigator.OnCollectionChanged(cursor);

        // Assert — a stateful inner navigator (Shuffle's history) must still see every commit unchanged.
        Assert.Equal(1, _inner.OnAdvancedCalls);
        Assert.Equal(1, _inner.OnMovedBackCalls);
        Assert.Equal(1, _inner.OnCollectionChangedCalls);
    }

    [Fact]
    public void InnerNavigator_ResolvedFreshEachCall()
    {
        // Arrange — the play-mode axes swap the underlying navigator instance under us, so the decorator must
        // resolve the inner lazily rather than capture one instance at construction.
        var first = new RecordingNavigator();
        var second = new RecordingNavigator();
        var current = (ITrackNavigator)first;
        var navigator = new QueueNavigator(_queue, () => current);
        var cursor = Cursor();

        // Act — first call routes to `first`, then the resolved inner changes and the next call follows it.
        navigator.OnAdvanced(cursor);
        current = second;
        navigator.OnAdvanced(cursor);

        // Assert
        Assert.Equal(1, first.OnAdvancedCalls);
        Assert.Equal(1, second.OnAdvancedCalls);
    }

    // Records which navigator calls it received and with what, so a decorator test can assert pure delegation.
    private sealed class RecordingNavigator : ITrackNavigator
    {
        public NextTrackSelection? NextToReturn { get; set; }
        public NextTrackSelection? PreviousToReturn { get; set; }
        public bool HasPreviousToReturn { get; set; }
        public int PeekNextCalls { get; private set; }
        public int PeekPreviousCalls { get; private set; }
        public int HasPreviousCalls { get; private set; }
        public int OnAdvancedCalls { get; private set; }
        public int OnMovedBackCalls { get; private set; }
        public int OnCollectionChangedCalls { get; private set; }

        public NextTrackSelection? PeekNext(PlaybackCursor cursor)
        {
            PeekNextCalls++;
            return NextToReturn;
        }

        public NextTrackSelection? PeekPrevious(PlaybackCursor cursor)
        {
            PeekPreviousCalls++;
            return PreviousToReturn;
        }

        public bool HasPrevious(PlaybackCursor cursor)
        {
            HasPreviousCalls++;
            return HasPreviousToReturn;
        }

        public void OnAdvanced(PlaybackCursor cursor) => OnAdvancedCalls++;

        public void OnMovedBack(PlaybackCursor cursor) => OnMovedBackCalls++;

        public void OnCollectionChanged(PlaybackCursor cursor) => OnCollectionChangedCalls++;
    }
}
