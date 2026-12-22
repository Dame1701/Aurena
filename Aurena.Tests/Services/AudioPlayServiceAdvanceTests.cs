// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reflection;
using System.Runtime.CompilerServices;
using Aurena.Audio;
using Aurena.Audio.Events;
using Aurena.Audio.Playback;
using Aurena.Core.Abstractions;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.Playback;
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

    // Tests model the historical "Normal" default (sequential + loop-all); production defaults to loop-off
    // via PlaybackModeSettings. Tests that exercise a specific loop mode set service.Loop explicitly.
    private AudioPlayService CreateService(Random? random = null)
        => new(_bus, _engine, [
            ], _crossfade, new PlaybackModeSettings
            {
                Loop = LoopMode.All
            }, new PlayQueueService(_bus),
            new OutputVolumeController(_engine, new NullOutputDeviceVolume(), new AudioOutputSettings()),
            NullLogger<AudioPlayService>.Instance, random);

    // The UI thread reads the playing collection and the playing index together (CanSkipPrevious → the cursor,
    // GetTrackFromIndex). Held as two separate volatile fields each stays individually fresh but can tear
    // relative to the other — a reader observing a new collection with a stale index (or vice versa). They must
    // instead be published through one volatile reference so a cross-thread read always sees a coherent pair.
    // This guard fails if the collection and index are ever split back into independent fields.
    [Fact]
    public void PlayingPositionIsPublishedAsOneVolatileReference_NotSeparateCollectionAndIndexFields()
    {
        var volatileFields = typeof(AudioPlayService)
            .GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
            .Where(f => f.GetRequiredCustomModifiers().Contains(typeof(IsVolatile)))
            .ToArray();

        // No standalone volatile index (value type) and no standalone volatile collection field: both live
        // inside one reference-typed snapshot instead.
        Assert.DoesNotContain(volatileFields, f => f.FieldType == typeof(int));
        Assert.DoesNotContain(volatileFields, f => f.FieldType == typeof(TrackCollection));

        // That single volatile reference carries both the collection and the index, so they are swapped as one.
        var position = Assert.Single(volatileFields, f => !f.FieldType.IsValueType);
        var carried = position.FieldType.GetProperties().Select(p => p.PropertyType).ToArray();
        Assert.Contains(typeof(TrackCollection), carried);
        Assert.Contains(typeof(int), carried);
    }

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

    // Drives the service into "currently playing index N of collection" under the given play axes,
    // then resets the recorded engine calls / published events so the test asserts only on the
    // action under test. The axes are set BEFORE playback starts because PreloadNext runs
    // immediately and is axis-sensitive.
    private AudioPlayService StartPlaying(
        TrackCollection collection, int index, bool shuffle = false, LoopMode loop = LoopMode.All,
        Random? random = null)
    {
        var service = CreateService(random);
        service.Shuffle = shuffle;
        service.Loop = loop;
        _bus.PublishTrackChange(collection, index);
        _engine.ClearReceivedCalls();
        _bus.Published.Clear();
        return service;
    }

    private bool PublishedTrackChanged(int index)
    {
        return _bus.Published.OfType<TrackChangedEvent>().Any(e => e.TrackIndex == index);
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

    // ── Play-mode persistence (restore + change notification) ────────────────

    [Fact]
    public void RestoresAxesFromPersistedSettings()
    {
        // Arrange + Act — the axes come up as they were last left.
        var service = new AudioPlayService(_bus, _engine, [
            ], _crossfade, new PlaybackModeSettings
            {
                Shuffle = true,
                Loop = LoopMode.One
            }, new PlayQueueService(_bus),
            new OutputVolumeController(_engine, new NullOutputDeviceVolume(), new AudioOutputSettings()),
            NullLogger<AudioPlayService>.Instance);

        // Assert
        Assert.True(service.Shuffle);
        Assert.Equal(LoopMode.One, service.Loop);
    }

    [Fact]
    public void RestoringAxes_DoesNotRepublishModeChanged()
    {
        // Arrange + Act — restoring writes the backing fields directly, so construction must not echo a
        // change event (which would immediately re-persist the just-loaded value).
        _ = new AudioPlayService(_bus, _engine, [
            ], _crossfade, new PlaybackModeSettings
            {
                Shuffle = true,
                Loop = LoopMode.All
            }, new PlayQueueService(_bus),
            new OutputVolumeController(_engine, new NullOutputDeviceVolume(), new AudioOutputSettings()),
            NullLogger<AudioPlayService>.Instance);

        // Assert
        Assert.Empty(_bus.Published.OfType<PlaybackModeChangedEvent>());
    }

    [Fact]
    public void ChangingShuffle_PublishesModeChangedForPersistence()
    {
        // Arrange — default axes (sequential, loop-all).
        var service = CreateService();
        _bus.Published.Clear();

        // Act
        service.Shuffle = true;

        // Assert — carries both current axes, so the persisted snapshot is complete.
        var e = Assert.Single(_bus.Published.OfType<PlaybackModeChangedEvent>());
        Assert.True(e.Shuffle);
        Assert.Equal(LoopMode.All, e.Loop);
    }

    [Fact]
    public void ChangingLoop_PublishesModeChangedForPersistence()
    {
        // Arrange
        var service = CreateService();
        _bus.Published.Clear();

        // Act
        service.Loop = LoopMode.One;

        // Assert
        var e = Assert.Single(_bus.Published.OfType<PlaybackModeChangedEvent>());
        Assert.Equal(LoopMode.One, e.Loop);
        Assert.False(e.Shuffle);
    }

    // ── Loop axis (LoopMode Off / All / One) ─────────────────────────────────

    [Fact]
    public void LoopOff_AtLastTrack_StopsAtEndOfCollection()
    {
        // Arrange — sequential, loop off, playing the last track. Nothing should be prerolled, so when the
        // track ends the engine's "nothing queued" signal (PlaybackEndedEvent) stops playback.
        var (collection, _) = Collection();
        var service = CreateService();
        service.Loop = LoopMode.Off;
        _bus.PublishTrackChange(collection, 2);

        // The peek past the last track is empty, so the engine is handed no next track.
        _engine.Received().PreloadNextTrack(null);
        _bus.Published.Clear();
        _engine.ClearReceivedCalls();

        // Act
        _bus.Publish(new PlaybackEndedEvent());

        // Assert — playback stopped rather than wrapping to the first track.
        Assert.Null(service.PlayingTrackCollection);
        _engine.Received().Stop();
        Assert.True(PublishedTrackChanged(-1));
    }

    [Fact]
    public void LoopOff_MidCollection_StillAdvances()
    {
        // Arrange — loop off only bites at the end; mid-collection it advances like Normal.
        var (collection, _) = Collection();
        var service = CreateService();
        service.Loop = LoopMode.Off;
        _bus.PublishTrackChange(collection, 0);
        _engine.ClearReceivedCalls();
        _bus.Published.Clear();

        // Act
        _bus.Publish(new TransitionStartedEvent(0));

        // Assert
        Assert.Equal(1, service.PlayingTrackIndex);
        Assert.True(PublishedTrackChanged(1));
    }

    [Fact]
    public void LoopAll_AtLastTrack_WrapsToFirst()
    {
        // Arrange — the same last-track position, but loop all, set through the new axis rather than the shim.
        var (collection, _) = Collection();
        var service = CreateService();
        service.Loop = LoopMode.All;
        _bus.PublishTrackChange(collection, 2);
        _bus.Published.Clear();

        // Act
        _bus.Publish(new TransitionStartedEvent(0));

        // Assert
        Assert.Equal(0, service.PlayingTrackIndex);
        Assert.True(PublishedTrackChanged(0));
    }

    [Fact]
    public void LoopOne_ViaAxis_StaysOnSameTrack()
    {
        // Arrange — repeat-one set directly on the loop axis drives the Repeat navigator regardless of order.
        var (collection, _) = Collection();
        var service = CreateService();
        service.Loop = LoopMode.One;
        _bus.PublishTrackChange(collection, 1);
        _bus.Published.Clear();

        // Act
        _bus.Publish(new TransitionStartedEvent(0));

        // Assert — looping is a transition back to the same index, not an advance.
        Assert.Equal(1, service.PlayingTrackIndex);
        Assert.True(PublishedTrackChanged(1));
    }

    [Fact]
    public void Shuffle_ViaAxis_AdvancesOffCurrentTrack()
    {
        // Arrange — the order axis set directly (not via the shim) drives the Shuffle navigator.
        var (collection, tracks) = Collection();
        var service = CreateService(new Random(12345));
        service.Shuffle = true;
        _bus.PublishTrackChange(collection, 0);
        _bus.Published.Clear();

        // Act
        _bus.Publish(new TransitionStartedEvent(0));

        // Assert
        Assert.InRange(service.PlayingTrackIndex, 0, tracks.Length - 1);
        Assert.NotEqual(0, service.PlayingTrackIndex);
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
        _engine.Received().Load(Same(tracks[3]));
    }

    [Fact]
    public void Transition_Provider_CrossCollectionSelection_SwitchesCollectionAndIndexGaplessly()
    {
        // Arrange — playing collection A, the override selects a track from a DIFFERENT collection B and
        // carries B on the selection. Index 2 is valid in A too, so a service that ignored the carried
        // collection would silently keep playing A at index 2 — the latent cross-album staleness this seam
        // removes. The advance must switch collection and index in one gapless step.
        var (collectionA, _) = Collection();
        var (collectionB, tracksB) = Collection(4);
        var service = CreateService();
        var navigator = new FakeNavigator(new NextTrackSelection(tracksB[2], 2, collectionB));
        service.SetNavigatorOverride(navigator);

        _bus.PublishTrackChange(collectionA, 0); // preloads the override selection
        _bus.Published.Clear();
        var collectionChangesBefore = navigator.CollectionChangedCount;

        // Act
        _bus.Publish(new TransitionStartedEvent(0));

        // Assert — playback moved to collection B at index 2, and the navigator was told the collection
        // changed so any collection-scoped state is regenerated against the new set.
        Assert.Equal(collectionB.CollectionId, service.PlayingTrackCollection!.CollectionId);
        Assert.Equal(2, service.PlayingTrackIndex);
        Assert.Equal(tracksB[2].Id, service.GetTrackFromIndex(2)!.Id);
        Assert.True(PublishedTrackChanged(2));
        Assert.Equal(collectionChangesBefore + 1, navigator.CollectionChangedCount);
    }

    [Fact]
    public void Transition_Provider_DuplicateTrackId_AdoptsCarriedIndex()
    {
        // Arrange — the jukebox path: an override navigator selects the SECOND occurrence of a duplicated
        // track, carrying its real index. The service must adopt that index, not reconstruct it to the first.
        var (collection, tracks) = DuplicateCollection();
        var service = CreateService();
        service.SetNavigatorOverride(new FakeNavigator(new NextTrackSelection(tracks[2], 2)));

        _bus.PublishTrackChange(collection, 0); // preloads the override selection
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
        service.Loop = LoopMode.One;

        // Act
        _bus.PublishTrackChange(collection, 1);

        // Assert
        _engine.Received().PreloadNextTrack(Same(tracks[1]));
    }

    [Fact]
    public void Transition_Repeat_StaysOnSameTrack()
    {
        // Arrange
        var (collection, _) = Collection();
        var service = StartPlaying(collection, 1, loop: LoopMode.One);

        // Act
        _bus.Publish(new TransitionStartedEvent(0));

        // Assert — looping is a transition back to the same index, not an advance.
        Assert.Equal(1, service.PlayingTrackIndex);
        Assert.True(PublishedTrackChanged(1));
    }

    [Fact]
    public void Transition_Shuffle_AdvancesToAnotherTrackInRange()
    {
        // Arrange
        var (collection, tracks) = Collection();
        var service = StartPlaying(collection, 0, true, random: new Random(12345));

        // Act
        _bus.Publish(new TransitionStartedEvent(0));

        // Assert — shuffle advances off the current track to a valid in-range position (exact seeded
        // ordering is pinned at the navigator level in ShuffleNavigatorTests).
        Assert.InRange(service.PlayingTrackIndex, 0, tracks.Length - 1);
        Assert.NotEqual(0, service.PlayingTrackIndex);
        Assert.True(PublishedTrackChanged(service.PlayingTrackIndex));
    }

    [Fact]
    public void Transition_Shuffle_VisitsEveryOtherTrackOnceBeforeRepeating()
    {
        // Arrange
        var (collection, tracks) = Collection();
        var service = StartPlaying(collection, 0, true, random: new Random(999));

        // Act — starting on track 0, the next (count - 1) advances should visit every other track exactly
        // once, so the whole collection is heard before any repeat.
        var visited = new List<int>
        {
            0
        };
        for (var i = 0; i < tracks.Length - 1; i++)
        {
            _bus.Publish(new TransitionStartedEvent(0)); // commit + consume the peeked entry
            visited.Add(service.PlayingTrackIndex);
            _bus.Publish(new TransitionCompletedEvent()); // preload (peek) the following entry
        }

        // Assert — every index visited exactly once.
        Assert.Equal(Enumerable.Range(0, tracks.Length), visited.OrderBy(i => i));
    }

    [Fact]
    public void Shuffle_SwitchingToSmallerCollection_PreloadsValidNextNotNull()
    {
        // Arrange — playing a large collection in shuffle leaves an order of indices into THAT collection.
        // Switching to a shorter one must regenerate against the new size: a stale index past the new
        // collection's end would resolve to no track, preload nothing, and stop playback dead at end-of-track.
        var (large, _) = Collection(8);
        var service = StartPlaying(large, 0, true, random: new Random(2));

        var (small, smallTracks) = Collection(2);
        _engine.ClearReceivedCalls();

        // Act
        _bus.PublishTrackChange(small, 0);

        // Assert — the prerolled next is a real track from the new collection, never null.
        _engine.Received().PreloadNextTrack(OneOf(smallTracks));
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
        _engine.Received().PreloadNextTrack(OneOf(filtered.OrderedTracks));
    }

    [Fact]
    public void Refresh_Shuffle_FilteredSmaller_DropsStaleQueueAndPreloadsValid()
    {
        // Arrange — same shrink, but in shuffle: the order holds indices into the old (larger) set, so
        // without regenerating it the peeked entry is out of range, preloads nothing, and playback stops dead.
        var (full, _) = Collection(8);
        var service = StartPlaying(full, 0, true, random: new Random(2));

        var filtered = new TrackCollection
        {
            CollectionId = full.CollectionId,
            OrderedTracks = full.OrderedTracks.Take(2).ToList()
        };
        _engine.ClearReceivedCalls();

        // Act
        _bus.PublishCollectionRefresh(filtered);

        // Assert
        _engine.Received().PreloadNextTrack(OneOf(filtered.OrderedTracks));
        _engine.DidNotReceive().PreloadNextTrack(null);
    }

    [Fact]
    public void Refresh_DuplicateTrackId_KeepsPlayingIndexOnActualOccurrence()
    {
        // Arrange — playing the SECOND occurrence (index 2) of a duplicated track id. An in-place refresh that
        // keeps the same tracks must leave playback on that second occurrence; reconstructing the position by a
        // first-match id scan would relocate it to the FIRST occurrence (index 0).
        var (collection, _) = DuplicateCollection();
        var service = StartPlaying(collection, 2);

        var refreshed = new TrackCollection
        {
            CollectionId = collection.CollectionId, // same identity, same contents in the same order
            OrderedTracks = collection.OrderedTracks.ToList()
        };

        // Act
        _bus.PublishCollectionRefresh(refreshed);

        // Assert — still on the second occurrence, not relocated to the first.
        Assert.Equal(2, service.PlayingTrackIndex);
    }

    [Fact]
    public void Refresh_DuplicateTrackId_FilteredSmaller_RelocatesToSurvivingOccurrence()
    {
        // Arrange — same second-occurrence setup, but the refresh drops the B between the two A's. The playing
        // entry (the second A) survives and shifts from index 2 to index 1; the carried identity must follow it
        // there rather than land on the first A.
        var (collection, _) = DuplicateCollection(); // 0=A, 1=B, 2=A, 3=C
        var service = StartPlaying(collection, 2);

        var filtered = new TrackCollection
        {
            CollectionId = collection.CollectionId,
            OrderedTracks =
            [
                collection.OrderedTracks[0], // A
                collection.OrderedTracks[2], // A (the one playing)
                collection.OrderedTracks[3] // C
            ]
        };

        // Act
        _bus.PublishCollectionRefresh(filtered);

        // Assert — the second A, now at index 1.
        Assert.Equal(1, service.PlayingTrackIndex);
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
        var service = CreateService(); // default axes: sequential, loop all

        // Act
        _bus.PublishTrackChange(collection, 0);

        // Assert — even with crossfade off the engine must hold a prerolled next for the instant swap.
        _engine.Received().PreloadNextTrack(Same(tracks[1]));
    }

    // ── Natural advance, provider (jukebox / playlist) ───────────────────────

    [Fact]
    public void Transition_Provider_AdvancesToProviderTrackAndConsumesOverrideOnce()
    {
        // Arrange
        var (collection, tracks) = Collection();
        var service = CreateService();
        var navigator = new FakeNavigator(new NextTrackSelection(tracks[2], 2));
        service.SetNavigatorOverride(navigator);

        _bus.PublishTrackChange(collection, 0); // preloads the override track
        _bus.Published.Clear();

        // Act
        _bus.Publish(new TransitionStartedEvent(0));

        // Assert — the override committed once (OnAdvanced), advancing to its carried index.
        Assert.Equal(2, service.PlayingTrackIndex);
        Assert.Equal(1, navigator.AdvancedCount);
        Assert.True(PublishedTrackChanged(2));
    }

    [Fact]
    public void PlaybackEnded_OverrideReturningNull_StopsPlayback()
    {
        // Arrange
        var (collection, _) = Collection();
        var service = CreateService();
        var navigator = new FakeNavigator(null);
        service.SetNavigatorOverride(navigator);

        _bus.PublishTrackChange(collection, 0); // preloads nothing
        _bus.Published.Clear();

        // Act
        _bus.Publish(new PlaybackEndedEvent());

        // Assert — the override is told it ran dry (OnAdvanced) before playback stops.
        Assert.Null(service.PlayingTrackCollection);
        Assert.Equal(1, navigator.AdvancedCount);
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
    public void Transition_Faded_Override_AdvancesToPendingAndConsumesOnce()
    {
        // Arrange
        _crossfade.Enabled = true;
        var (collection, tracks) = Collection();
        var service = CreateService();
        var navigator = new FakeNavigator(new NextTrackSelection(tracks[2], 2));
        service.SetNavigatorOverride(navigator);

        _bus.PublishTrackChange(collection, 0); // preloads the override track
        _bus.Published.Clear();

        // Act
        _bus.Publish(new TransitionStartedEvent(2.0));

        // Assert
        Assert.Equal(2, service.PlayingTrackIndex);
        Assert.Equal(1, navigator.AdvancedCount);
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
        _engine.Received().PreloadNextTrack(Same(tracks[2]));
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
        _engine.Received().Load(Same(tracks[1]));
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
        _engine.Received().Load(Same(tracks[2]));
    }

    // ── Play queue ("Up Next") enqueue + drain + context resume ──────────────

    [Fact]
    public void Enqueue_PlayNext_PlaysQueuedTrackThenResumesContext()
    {
        // Arrange — playing C[0] (sequential, loop all). "Play Next" the far track C[2].
        var (collection, _) = Collection(4);
        var service = StartPlaying(collection, 0);

        // Act — enqueue, then let the engine transition to the prerolled (queued) track.
        _bus.Publish(new EnqueueTrackRequestedEvent(TrackCollectionSnapshot.From(collection), 2, QueuePosition.Next));
        _bus.Publish(new TransitionStartedEvent(0));

        // Assert — the queued C[2] is now playing.
        Assert.Equal(2, service.PlayingTrackIndex);
        Assert.True(PublishedTrackChanged(2));

        // Act — after the queued track, the context resumes at its natural next (C[1], what followed C[0]).
        _bus.Publish(new TransitionCompletedEvent()); // preload the resume
        _bus.Publish(new TransitionStartedEvent(0)); // advance onto it

        // Assert
        Assert.Equal(1, service.PlayingTrackIndex);
        Assert.True(PublishedTrackChanged(1));
    }

    [Fact]
    public void Enqueue_CrossCollection_PlaysQueuedThenResumesOriginalCollection()
    {
        // Arrange — playing collection C; queue a track from a different collection D.
        var (context, _) = Collection();
        var (other, _) = Collection(4);
        var service = StartPlaying(context, 0);

        // Act — enqueue D[2] and transition onto it.
        _bus.Publish(new EnqueueTrackRequestedEvent(TrackCollectionSnapshot.From(other), 2, QueuePosition.Next));
        _bus.Publish(new TransitionStartedEvent(0));

        // Assert — playing D[2] (collection switched gaplessly).
        Assert.Equal(other.CollectionId, service.PlayingTrackCollection!.CollectionId);
        Assert.Equal(2, service.PlayingTrackIndex);

        // Act — resume: back to C at its natural next (C[1]).
        _bus.Publish(new TransitionCompletedEvent());
        _bus.Publish(new TransitionStartedEvent(0));

        // Assert — switched back to the context collection.
        Assert.Equal(context.CollectionId, service.PlayingTrackCollection!.CollectionId);
        Assert.Equal(1, service.PlayingTrackIndex);
    }

    [Fact]
    public void Enqueue_CrossCollection_TrackChangedCarriesQueuedCollection()
    {
        // The scrobbler / play-history bug: draining a queued track from a DIFFERENT collection advances
        // through CommitAdvanceTo, which used to publish TrackChangedEvent with only an index. Downstream
        // consumers that cache the collection from the (fresh-load-only) MediaEngineTrackChangedEvent then
        // resolved that index against the stale, wrong collection and silently never scrobbled/recorded it.
        // The advance must carry the collection the index points into.
        var (context, _) = Collection();
        var (other, _) = Collection(4);
        var service = StartPlaying(context, 0);
        _bus.Publish(new EnqueueTrackRequestedEvent(TrackCollectionSnapshot.From(other), 2, QueuePosition.Next));
        _bus.Published.Clear();

        // Act — transition onto the queued cross-collection head.
        _bus.Publish(new TransitionStartedEvent(0));

        // Assert — the published TrackChangedEvent carries the queued collection + index as one coherent pair.
        var e = Assert.Single(_bus.Published.OfType<TrackChangedEvent>());
        Assert.Equal(2, e.TrackIndex);
        Assert.Equal(other.CollectionId, e.Collection!.CollectionId);
    }

    [Fact]
    public void FreshLoad_TrackChangedCarriesPlayingCollection()
    {
        // A fresh load must also carry the collection, so a consumer never needs the separate
        // MediaEngineTrackChangedEvent to know which collection the index belongs to.
        var (collection, _) = Collection();
        var service = CreateService();
        _bus.Published.Clear();

        // Act
        _bus.PublishTrackChange(collection, 1);

        // Assert
        var e = Assert.Single(_bus.Published.OfType<TrackChangedEvent>());
        Assert.Equal(1, e.TrackIndex);
        Assert.Equal(collection.CollectionId, e.Collection!.CollectionId);
    }

    [Fact]
    public void FreshLoad_DoesNotSeekTheEngine()
    {
        // Starting a track routed a redundant Position=0 to the engine BEFORE Load swapped it in. On the
        // routing engine that seek lands on the still-primary OUTGOING provider; for the retro engine a
        // seek to 0 is a full RestartSound that re-renders the tune from the top into the live pipeline —
        // so you hear the first fraction replay before the load flushes it (the "retro repeats the first
        // second" glitch). A load must never seek: it installs a fresh engine that already starts at 0.
        var (collection, _) = Collection();
        var service = CreateService();

        // Act — press play on a track (a fresh load).
        _bus.PublishTrackChange(collection, 0);

        // Assert — the track loaded, but no seek was issued on the engine.
        _engine.Received().Load(Arg.Any<ITrack>());
        _engine.DidNotReceive().Position = Arg.Any<float>();
    }

    [Fact]
    public void Enqueue_NothingPlaying_StartsThatTrack()
    {
        // Arrange — nothing playing: with no context to resume and no transition cycle to drive the queue,
        // enqueuing behaves like pressing play on that track.
        var (collection, _) = Collection();
        var service = CreateService();

        // Act
        _bus.Publish(new EnqueueTrackRequestedEvent(TrackCollectionSnapshot.From(collection), 1, QueuePosition.Next));

        // Assert
        Assert.Equal(collection.CollectionId, service.PlayingTrackCollection!.CollectionId);
        Assert.Equal(1, service.PlayingTrackIndex);
    }

    [Fact]
    public void Enqueue_ThenStartNewCollection_QueueResumesToNewContextNotOld()
    {
        // Arrange — playing album C, queue a track, then the user starts a DIFFERENT album E (a fresh load).
        // Starting a new context must re-base the queue: after the queued track, playback resumes into E,
        // not back into the album C that was playing when the track was queued.
        var (first, _) = Collection(); // C
        var (second, _) = Collection(); // E
        var service = StartPlaying(first, 0);
        _bus.Publish(new EnqueueTrackRequestedEvent(TrackCollectionSnapshot.From(first), 2, QueuePosition.Next));

        // Act — start the new album E (fresh load re-bases the context).
        _bus.PublishTrackChange(second, 0);

        // The queued C[2] still plays next…
        _bus.Publish(new TransitionStartedEvent(0));
        Assert.Equal(first.CollectionId, service.PlayingTrackCollection!.CollectionId);
        Assert.Equal(2, service.PlayingTrackIndex);

        // …then the context resumes into E (the new base), at E's natural next (index 1) — not back into C.
        _bus.Publish(new TransitionCompletedEvent());
        _bus.Publish(new TransitionStartedEvent(0));

        // Assert
        Assert.Equal(second.CollectionId, service.PlayingTrackCollection!.CollectionId);
        Assert.Equal(1, service.PlayingTrackIndex);
    }

    [Fact]
    public void Enqueue_ManualNext_PlaysQueuedHeadFromItsOwnCollection()
    {
        // Arrange — playing collection C; a cross-collection track D[2] is queued. A manual Next must load the
        // queued head from ITS collection (D), not re-index into C.
        var (context, _) = Collection();
        var (other, tracks) = Collection(4);
        var service = StartPlaying(context, 0);
        _bus.Publish(new EnqueueTrackRequestedEvent(TrackCollectionSnapshot.From(other), 2, QueuePosition.Next));

        // Act
        service.SkipNextTrack();

        // Assert — the queued D[2] is now playing, from collection D.
        Assert.Equal(other.CollectionId, service.PlayingTrackCollection!.CollectionId);
        Assert.Equal(2, service.PlayingTrackIndex);
        _engine.Received().Load(Same(tracks[2]));
    }

    [Fact]
    public void StartPlayQueue_WhenStopped_PlaysAndConsumesHead()
    {
        // Arrange — nothing playing, a queue entry restored (as on relaunch). There is no current track for
        // the normal advance to run from, so only an explicit start can kick it off.
        var (collection, _) = Collection();
        var service = CreateService();
        _bus.Publish(new RestorePlayQueueRequestedEvent(
        [
            new RestoredPlayQueueEntry(Guid.NewGuid(), TrackCollectionSnapshot.From(collection), 1)
        ]));

        // Act — the transport Play button (nothing loaded) requests a queue start.
        _bus.Publish(new StartPlayQueueRequestedEvent());

        // Assert — the head is now playing, and it was consumed from the queue.
        Assert.Equal(collection.CollectionId, service.PlayingTrackCollection!.CollectionId);
        Assert.Equal(1, service.PlayingTrackIndex);
        Assert.False(service.PlayingTrackCollection is null);
    }

    [Fact]
    public void StartPlayQueue_WhenAlreadyPlaying_IsIgnored()
    {
        // Arrange — already playing; a queued entry sits behind the current track.
        var (playing, _) = Collection();
        var (queued, _) = Collection(4);
        var service = StartPlaying(playing, 0);
        _bus.Publish(new EnqueueTrackRequestedEvent(TrackCollectionSnapshot.From(queued), 2, QueuePosition.Next));
        _bus.Published.Clear();

        // Act — a spurious start request must not hijack the current track.
        _bus.Publish(new StartPlayQueueRequestedEvent());

        // Assert — still on the original track; the queue drains naturally later.
        Assert.Equal(playing.CollectionId, service.PlayingTrackCollection!.CollectionId);
        Assert.Equal(0, service.PlayingTrackIndex);
    }

    [Fact]
    public void EmptyQueue_TransitionAdvancesExactlyAsBefore()
    {
        // Arrange — the golden invariant at the service level: with an empty queue, a natural transition
        // advances identically to the no-queue behaviour pinned by Transition_Normal_AdvancesToNextIndex.
        var (collection, _) = Collection();
        var service = StartPlaying(collection, 0);

        // Act
        _bus.Publish(new TransitionStartedEvent(0));

        // Assert
        Assert.Equal(1, service.PlayingTrackIndex);
        Assert.True(PublishedTrackChanged(1));
    }

    // The play boundary freezes every track into an immutable by-value TrackSnapshot, so the engine is handed
    // a copy — never the caller's instance. Assert by Id: the stable identity the snapshot preserves and the
    // one the service itself navigates by (AudioPlayService.IndexOf compares Id).
    private static ITrack Same(ITrack expected)
        => Arg.Is<ITrack>(t => t.Id == expected.Id);

    private static ITrack? OneOf(IEnumerable<ITrack> expected)
        => Arg.Is<ITrack?>(t => t != null && expected.Any(x => x.Id == t.Id));

    // ── Test doubles ────────────────────────────────────────────────────────

    // Synchronous, single-threaded bus so the (re-entrant) event chains are deterministic.
    // The production MemoryMessageBus is async per-subscriber; here every handler runs
    // inline on the test thread, which is what makes before/after behaviour comparable.

    // Stands in for an external override navigator (the Jukebox seam): always peeks the same fixed
    // selection and counts how many times its forward move was committed, so a test can assert the
    // service consumed the override exactly once per advance.
    private sealed class FakeNavigator(NextTrackSelection? next) : ITrackNavigator
    {
        public int AdvancedCount { get; private set; }

        public int CollectionChangedCount { get; private set; }

        public NextTrackSelection? PeekNext(PlaybackCursor cursor) => next;

        public NextTrackSelection? PeekPrevious(PlaybackCursor cursor) => null;

        public bool HasPrevious(PlaybackCursor cursor) => false;

        public void OnAdvanced(PlaybackCursor cursor) => AdvancedCount++;

        public void OnMovedBack(PlaybackCursor cursor)
        {
        }

        public void OnCollectionChanged(PlaybackCursor cursor) => CollectionChangedCount++;
    }
}