using Aurena.Audio;
using Aurena.Audio.Events;
using Aurena.Core.Abstractions;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.Services;
using Aurena.Core.TypedIds;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Aurena.Tests.Services;

// Pins the track-advance behaviour of AudioPlayService under the single-transition model:
// every advance flows through one path — the service preloads the next track, then commits the
// logical advance when the engine publishes TransitionStartedEvent (gapless = a 0-second fade).
// Repeat preloads the current track again so it loops through that same path; PlaybackEndedEvent
// is the "nothing prerolled" signal, reached only when an external provider has run dry (stop).
public class AudioPlayServiceAdvanceTests
{
    private readonly SyncBus _bus = new();
    private readonly CrossfadeSettings _crossfade = new();
    private readonly IMediaPlayerEngine _engine = Substitute.For<IMediaPlayerEngine>();

    private AudioPlayService CreateService(Random? random = null)
        => new(_bus, _engine, [
        ], _crossfade, NullLogger<AudioPlayService>.Instance, random);

    private static (TrackCollection Collection, ITrack[] Tracks) Collection(int count = 3)
    {
        var tracks = Enumerable.Range(0, count)
            .Select(i => SharedTestData.Track(index: i, name: $"t{i}"))
            .ToArray();
        var collection = new TrackCollection
        {
            CollectionId = Guid.NewGuid(),
            OrderedTracks = tracks.ToList()
        };
        return (collection, tracks);
    }

    // A collection holding the same track id twice — a playlist with the same song added twice.
    // Positions: 0=A, 1=B, 2=A(same id as 0), 3=C.
    private static (TrackCollection Collection, ITrack[] Tracks) DuplicateCollection()
    {
        var dupId = TrackId.Generate();
        var tracks = new[]
        {
            SharedTestData.Track(index: 0, name: "A", id: dupId),
            SharedTestData.Track(index: 1, name: "B"),
            SharedTestData.Track(index: 2, name: "A", id: dupId),
            SharedTestData.Track(index: 3, name: "C")
        };
        var collection = new TrackCollection
        {
            CollectionId = Guid.NewGuid(),
            OrderedTracks = tracks.ToList()
        };
        return (collection, tracks);
    }

    // Drives the service into "currently playing index N of collection" under the given play mode,
    // then resets the recorded engine calls / published events so the test asserts only on the
    // action under test. The mode is set BEFORE playback starts because PreloadNext runs
    // immediately and is mode-sensitive.
    private AudioPlayService StartPlaying(
        TrackCollection collection, int index, TrackPlayMode mode = TrackPlayMode.Normal, Random? random = null)
    {
        var service = CreateService(random);
        service.TrackPlayMode = mode;
        _bus.PublishTrackChange(collection, index);
        _engine.ClearReceivedCalls();
        _bus.Published.Clear();
        return service;
    }

    private bool PublishedTrackChanged(int index)
    {
        return _bus.Published.OfType<TrackChangedEvent>().Any(e => e.TrackIndex == index);
    }

    // Reproduces AudioPlayService.RepopulateShuffleQueue exactly (same seed, same Range,
    // same OrderBy(_ => Next())) so a seeded run has a predictable visiting order.
    private static List<int> SeededShuffleOrder(int seed, int count)
    {
        var random = new Random(seed);
        return Enumerable.Range(0, count).OrderBy(_ => random.Next()).ToList();
    }

    // ── Natural advance, built-in modes ─────────────────────────────────────

    [Fact]
    public void Transition_Normal_AdvancesToNextIndex()
    {
        // Arrange
        var (collection, _) = Collection();
        var service = StartPlaying(collection, 0);

        // Act
        _bus.Publish(new TransitionStartedEvent(0));

        // Assert
        Assert.Equal(1, service.PlayingTrackIndex);
        Assert.True(PublishedTrackChanged(1));
    }

    [Fact]
    public void Transition_Normal_AtLastTrackWrapsToFirst()
    {
        // Arrange
        var (collection, _) = Collection();
        var service = StartPlaying(collection, 2);

        // Act
        _bus.Publish(new TransitionStartedEvent(0));

        // Assert
        Assert.Equal(0, service.PlayingTrackIndex);
        Assert.True(PublishedTrackChanged(0));
    }

    // ── Duplicate track id (same song twice in one collection) ───────────────

    [Fact]
    public void Transition_DuplicateTrackId_AdvancesFromActualPositionNotFirstOccurrence()
    {
        // Arrange — playing the SECOND occurrence of the duplicated track (index 2). Reconstructing the
        // position by id would find the FIRST occurrence (index 0) and advance to 1; the carried index must
        // advance from the real position instead.
        var (collection, _) = DuplicateCollection();
        var service = StartPlaying(collection, 2);

        // Act
        _bus.Publish(new TransitionStartedEvent(0));

        // Assert — 2 → 3 (C), not first-occurrence+1 (1, B).
        Assert.Equal(3, service.PlayingTrackIndex);
        Assert.True(PublishedTrackChanged(3));
    }

    [Fact]
    public void SkipNext_DuplicateTrackId_AdvancesFromActualPosition()
    {
        // Arrange — same setup, exercised through the skip entry point rather than a natural transition.
        var (collection, tracks) = DuplicateCollection();
        var service = StartPlaying(collection, 2);

        // Act
        service.SkipNextTrack();

        // Assert — 2 → 3 (C), not first-occurrence+1 (1, B).
        Assert.Equal(3, service.PlayingTrackIndex);
        _engine.Received().Load(tracks[3]);
    }

    [Fact]
    public void Transition_Provider_DuplicateTrackId_AdoptsCarriedIndex()
    {
        // Arrange — the jukebox path: a provider selects the SECOND occurrence of a duplicated track,
        // carrying its real index. The service must adopt that index, not reconstruct it to the first.
        var (collection, tracks) = DuplicateCollection();
        var service = CreateService();
        service.NextTrackProvider = () => new NextTrackSelection(tracks[2], 2);

        _bus.PublishTrackChange(collection, 0); // preloads the provider selection
        _bus.Published.Clear();

        // Act
        _bus.Publish(new TransitionStartedEvent(0));

        // Assert
        Assert.Equal(2, service.PlayingTrackIndex);
        Assert.True(PublishedTrackChanged(2));
    }

    [Fact]
    public void Repeat_PreloadsCurrentTrackAsNext()
    {
        // Arrange — Repeat must queue the current track as "next" so the engine can loop it through
        // the normal transition path (a crossfade when enabled, otherwise a gapless instant swap).
        var (collection, tracks) = Collection();
        var service = CreateService();
        service.TrackPlayMode = TrackPlayMode.Repeat;

        // Act
        _bus.PublishTrackChange(collection, 1);

        // Assert
        _engine.Received().PreloadNextTrack(tracks[1]);
    }

    [Fact]
    public void Transition_Repeat_StaysOnSameTrack()
    {
        // Arrange
        var (collection, _) = Collection();
        var service = StartPlaying(collection, 1, TrackPlayMode.Repeat);

        // Act
        _bus.Publish(new TransitionStartedEvent(0));

        // Assert — looping is a transition back to the same index, not an advance.
        Assert.Equal(1, service.PlayingTrackIndex);
        Assert.True(PublishedTrackChanged(1));
    }

    [Fact]
    public void Transition_Shuffle_AdvancesToSeededDeterministicTrack()
    {
        // Arrange
        const int seed = 12345;
        var (collection, tracks) = Collection();
        var service = StartPlaying(collection, 0, TrackPlayMode.Shuffle, new Random(seed));

        // Act
        _bus.Publish(new TransitionStartedEvent(0));

        // Assert
        var expected = SeededShuffleOrder(seed, tracks.Length)[0];
        Assert.Equal(expected, service.PlayingTrackIndex);
    }

    [Fact]
    public void Transition_Shuffle_VisitsEveryTrackOnceBeforeRepeating()
    {
        // Arrange
        const int seed = 999;
        var (collection, tracks) = Collection();
        var service = StartPlaying(collection, 0, TrackPlayMode.Shuffle, new Random(seed));

        // Act
        var visited = new List<int>();
        for (var i = 0; i < tracks.Length; i++)
        {
            _bus.Publish(new TransitionStartedEvent(0)); // commit + dequeue the peeked entry
            visited.Add(service.PlayingTrackIndex);
            _bus.Publish(new TransitionCompletedEvent()); // preload (peek) the following entry
        }

        // Assert
        Assert.Equal(SeededShuffleOrder(seed, tracks.Length), visited);
        Assert.Equal(tracks.Length, visited.Distinct().Count());
    }

    [Fact]
    public void Transition_Shuffle_DequeuesThePeekedEntryExactlyOnce()
    {
        // Arrange
        const int seed = 77;
        var (collection, tracks) = Collection();
        var service = StartPlaying(collection, 0, TrackPlayMode.Shuffle, new Random(seed));

        // Act
        _bus.Publish(new TransitionStartedEvent(0)); // dequeues the peeked entry

        // Assert
        var expected = SeededShuffleOrder(seed, tracks.Length)[0];
        Assert.Equal(expected, service.PlayingTrackIndex);
        Assert.True(PublishedTrackChanged(expected));
    }

    [Fact]
    public void Shuffle_SwitchingToSmallerCollection_PreloadsValidNextNotNull()
    {
        // Arrange — playing a large collection in shuffle leaves a queue of indices into THAT
        // collection. Switching to a shorter one must drop that queue: a stale index past the new
        // collection's end resolves to no track, preloads nothing, and playback stops dead at
        // end-of-track (the queue entry is never dequeued, so every subsequent track wedges too).
        const int seed = 2;
        var (large, _) = Collection(8);
        Assert.True(SeededShuffleOrder(seed, 8)[0] >= 2,
            "seed must leave the shuffle queue fronted by an index out of range for the smaller collection");
        var service = StartPlaying(large, 0, TrackPlayMode.Shuffle, new Random(seed));

        var (small, smallTracks) = Collection(2);
        _engine.ClearReceivedCalls();

        // Act
        _bus.PublishTrackChange(small, 0);

        // Assert — the prerolled next is a real track from the new collection, never null.
        _engine.Received().PreloadNextTrack(Arg.Is<ITrack?>(t => t != null && smallTracks.Contains(t)));
        _engine.DidNotReceive().PreloadNextTrack(null);
        Assert.NotNull(service.PlayingTrackCollection);
    }

    // ── In-place collection refresh (live filter change) ─────────────────────

    [Fact]
    public void Refresh_SameCollectionFilteredSmaller_AdoptsNewSetAndPreloadsFromIt()
    {
        // Arrange — a live filter change (e.g. retro min-subsong-duration) shrinks the playing collection
        // in place, keeping its id. The service must adopt the smaller set so the next preloaded track is
        // drawn from it, not from the stale, unfiltered tracks.
        var (full, _) = Collection(6);
        var service = StartPlaying(full, 0);

        var filtered = new TrackCollection
        {
            CollectionId = full.CollectionId, // same identity, fewer tracks
            OrderedTracks = full.OrderedTracks.Take(2).ToList()
        };
        _engine.ClearReceivedCalls();

        // Act
        _bus.PublishCollectionRefresh(filtered);

        // Assert
        Assert.Equal(2, service.PlayingTrackCollection!.OrderedTracks.Count);
        _engine.Received().PreloadNextTrack(Arg.Is<ITrack?>(t => t != null && filtered.OrderedTracks.Contains(t)));
    }

    [Fact]
    public void Refresh_Shuffle_FilteredSmaller_DropsStaleQueueAndPreloadsValid()
    {
        // Arrange — same shrink, but in shuffle: the queue holds indices into the old (larger) set, so
        // without dropping it the peeked entry is out of range, preloads nothing, and playback stops dead.
        const int seed = 2;
        var (full, _) = Collection(8);
        Assert.True(SeededShuffleOrder(seed, 8)[0] >= 2,
            "seed must leave the shuffle queue fronted by an index out of range for the filtered collection");
        var service = StartPlaying(full, 0, TrackPlayMode.Shuffle, new Random(seed));

        var filtered = new TrackCollection
        {
            CollectionId = full.CollectionId,
            OrderedTracks = full.OrderedTracks.Take(2).ToList()
        };
        _engine.ClearReceivedCalls();

        // Act
        _bus.PublishCollectionRefresh(filtered);

        // Assert
        _engine.Received().PreloadNextTrack(Arg.Is<ITrack?>(t => t != null && filtered.OrderedTracks.Contains(t)));
        _engine.DidNotReceive().PreloadNextTrack(null);
    }

    [Fact]
    public void Refresh_DifferentCollection_IsIgnored()
    {
        // Arrange — a refresh for a collection that isn't the one playing must not touch playback.
        var (playing, _) = Collection();
        var service = StartPlaying(playing, 0);

        var (other, _) = Collection(2); // different id
        _engine.ClearReceivedCalls();

        // Act
        _bus.PublishCollectionRefresh(other);

        // Assert
        Assert.Equal(playing.CollectionId, service.PlayingTrackCollection!.CollectionId);
        Assert.Equal(3, service.PlayingTrackCollection.OrderedTracks.Count);
        _engine.DidNotReceive().PreloadNextTrack(Arg.Any<ITrack?>());
    }

    // ── Always-preload (the key new behaviour) ───────────────────────────────

    [Fact]
    public void Gapless_CrossfadeDisabled_StillPreloadsTheNextTrack()
    {
        // Arrange
        _crossfade.Enabled = false;
        var (collection, tracks) = Collection();
        var service = CreateService();
        service.TrackPlayMode = TrackPlayMode.Normal;

        // Act
        _bus.PublishTrackChange(collection, 0);

        // Assert — even with crossfade off the engine must hold a prerolled next for the instant swap.
        _engine.Received().PreloadNextTrack(tracks[1]);
    }

    // ── Natural advance, provider (jukebox / playlist) ───────────────────────

    [Fact]
    public void Transition_Provider_AdvancesToProviderTrackAndInvokesCallbackOnce()
    {
        // Arrange
        var (collection, tracks) = Collection();
        var service = CreateService();
        var advanced = 0;
        service.TrackAdvancedByProvider = () => advanced++;
        service.NextTrackProvider = () => new NextTrackSelection(tracks[2], 2);

        _bus.PublishTrackChange(collection, 0); // preloads the provider track
        _bus.Published.Clear();

        // Act
        _bus.Publish(new TransitionStartedEvent(0));

        // Assert
        Assert.Equal(2, service.PlayingTrackIndex);
        Assert.Equal(1, advanced);
        Assert.True(PublishedTrackChanged(2));
    }

    [Fact]
    public void PlaybackEnded_ProviderReturningNull_StopsPlayback()
    {
        // Arrange
        var (collection, _) = Collection();
        var service = CreateService();
        var advanced = 0;
        service.TrackAdvancedByProvider = () => advanced++;
        service.NextTrackProvider = () => null;

        _bus.PublishTrackChange(collection, 0); // preloads nothing
        _bus.Published.Clear();

        // Act
        _bus.Publish(new PlaybackEndedEvent());

        // Assert
        Assert.Null(service.PlayingTrackCollection);
        Assert.Equal(1, advanced);
        _engine.Received().Stop();
        Assert.True(PublishedTrackChanged(-1));
    }

    // ── Faded transition ──────────────────────────────────────────────────────

    [Fact]
    public void Transition_Faded_BuiltIn_AdvancesToPreloadedNextIndex()
    {
        // Arrange
        _crossfade.Enabled = true;
        var (collection, _) = Collection();
        var service = StartPlaying(collection, 0);

        // Act
        _bus.Publish(new TransitionStartedEvent(2.0));

        // Assert
        Assert.Equal(1, service.PlayingTrackIndex);
        Assert.True(PublishedTrackChanged(1));
    }

    [Fact]
    public void Transition_Faded_Provider_AdvancesToPendingAndInvokesCallback()
    {
        // Arrange
        _crossfade.Enabled = true;
        var (collection, tracks) = Collection();
        var service = CreateService();
        service.NextTrackProvider = () => new NextTrackSelection(tracks[2], 2);
        var advanced = 0;
        service.TrackAdvancedByProvider = () => advanced++;

        _bus.PublishTrackChange(collection, 0); // preloads the provider track
        _bus.Published.Clear();

        // Act
        _bus.Publish(new TransitionStartedEvent(2.0));

        // Assert
        Assert.Equal(2, service.PlayingTrackIndex);
        Assert.Equal(1, advanced);
        Assert.True(PublishedTrackChanged(2));
    }

    [Fact]
    public void TransitionCompleted_PreloadsTheFollowingTrack()
    {
        // Arrange
        _crossfade.Enabled = true;
        var (collection, tracks) = Collection();
        var service = StartPlaying(collection, 0);
        _bus.Publish(new TransitionStartedEvent(0)); // now playing index 1
        _engine.ClearReceivedCalls();

        // Act
        _bus.Publish(new TransitionCompletedEvent());

        // Assert
        _engine.Received().PreloadNextTrack(tracks[2]);
    }

    // ── Explicit skip (a direct, fresh load — not a prerolled transition) ─────

    [Fact]
    public void SkipNext_AdvancesToNextIndex()
    {
        // Arrange
        var (collection, tracks) = Collection();
        var service = StartPlaying(collection, 0);

        // Act
        service.SkipNextTrack();

        // Assert
        Assert.Equal(1, service.PlayingTrackIndex);
        _engine.Received().Load(tracks[1]);
    }

    [Fact]
    public void SkipPrevious_AtFirstTrackWrapsToLast()
    {
        // Arrange
        var (collection, tracks) = Collection();
        var service = StartPlaying(collection, 0);

        // Act
        service.SkipPreviousTrack();

        // Assert
        Assert.Equal(2, service.PlayingTrackIndex);
        _engine.Received().Load(tracks[2]);
    }

    // ── Test doubles ────────────────────────────────────────────────────────

    // Synchronous, single-threaded bus so the (re-entrant) event chains are deterministic.
    // The production MemoryMessageBus is async per-subscriber; here every handler runs
    // inline on the test thread, which is what makes before/after behaviour comparable.
}