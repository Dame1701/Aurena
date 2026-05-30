using Audora.Core.Abstractions;
using Audora.Core.Configuration;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.Core.Services;
using Audora.Core.TypedIds;
using Audora.Infrastructure.Services;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Audora.Tests.Services;

// Pins the track-advance behaviour of AudioPlayService under the single-transition model:
// every advance flows through one path — the service preloads the next track, then commits the
// logical advance when the engine publishes TransitionStartedEvent (gapless = a 0-second fade).
// PlaybackEndedEvent is the "nothing prerolled" signal (Repeat → loop, provider dry → stop).
public class AudioPlayServiceAdvanceTests
{
    private readonly SyncBus _bus = new();
    private readonly CrossfadeSettings _crossfade = new();
    private readonly IMediaPlayerEngine _engine = Substitute.For<IMediaPlayerEngine>();

    private AudioPlayService CreateService(Random? random = null) =>
        new(_bus, _engine, _crossfade, NullLogger<AudioPlayService>.Instance, random);

    private static (TrackCollection Collection, FakeTrack[] Tracks) Collection(int count = 3)
    {
        var tracks = Enumerable.Range(0, count)
            .Select(i => new FakeTrack { Index = i, Name = $"t{i}" })
            .ToArray();
        var collection = new TrackCollection
        {
            CollectionId = Guid.NewGuid(),
            OrderedTracks = tracks.Cast<ITrack>().ToList()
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
        _bus.Publish(new MediaEngineTrackChangedEvent(collection, index));
        _engine.ClearReceivedCalls();
        _bus.Published.Clear();
        return service;
    }

    private bool PublishedTrackChanged(int index) =>
        _bus.Published.OfType<TrackChangedEvent>().Any(e => e.TrackIndex == index);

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

    [Fact]
    public void PlaybackEnded_Repeat_StaysOnTrackAndDoesNotReload()
    {
        // Arrange
        var (collection, _) = Collection();
        var service = StartPlaying(collection, 1, TrackPlayMode.Repeat);

        // Act
        _bus.Publish(new PlaybackEndedEvent());

        // Assert
        Assert.Equal(1, service.PlayingTrackIndex);
        _engine.DidNotReceive().Load(Arg.Any<ITrack>());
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
        _bus.Publish(new MediaEngineTrackChangedEvent(collection, 0));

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
        service.NextTrackProvider = () => tracks[2];

        _bus.Publish(new MediaEngineTrackChangedEvent(collection, 0)); // preloads the provider track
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

        _bus.Publish(new MediaEngineTrackChangedEvent(collection, 0)); // preloads nothing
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
        service.NextTrackProvider = () => tracks[2];
        var advanced = 0;
        service.TrackAdvancedByProvider = () => advanced++;

        _bus.Publish(new MediaEngineTrackChangedEvent(collection, 0)); // preloads the provider track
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

    private sealed class FakeTrack : ITrack
    {
        public TrackId Id { get; } = TrackId.Generate();
        public string SourceId => "test";
        public string Name { get; init; } = string.Empty;
        public int Index { get; init; }
        public int DiscNumber => 1;
        public TimeSpan Duration => TimeSpan.FromMinutes(3);
        public string FilePath => "/x.flac";
        public int SubsongIndex => 0;
    }

    // Synchronous, single-threaded bus so the (re-entrant) event chains are deterministic.
    // The production WeakMemoryMessageBus is async per-subscriber; here every handler runs
    // inline on the test thread, which is what makes before/after behaviour comparable.
    private sealed class SyncBus : IMemoryMessageBus
    {
        private readonly Dictionary<Type, List<Delegate>> _handlers = new();
        public List<object> Published { get; } = [];

        public IDisposable Subscribe<T>(Action<T> handler) => Register(typeof(T), handler);
        public IDisposable SubscribeAsync<T>(Func<T, Task> handler) => Register(typeof(T), handler);
        public void Publish<T>(T domainEvent) where T : class => Dispatch(domainEvent);
        public void PublishSync<T>(T domainEvent) where T : class => Dispatch(domainEvent);

        private void Dispatch<T>(T domainEvent) where T : class
        {
            Published.Add(domainEvent);
            if (!_handlers.TryGetValue(typeof(T), out var list))
            {
                return;
            }

            foreach (var handler in list.ToArray())
            {
                switch (handler)
                {
                    case Action<T> action:
                        action(domainEvent);
                        break;
                    case Func<T, Task> asyncHandler:
                        asyncHandler(domainEvent).GetAwaiter().GetResult();
                        break;
                }
            }
        }

        private IDisposable Register(Type type, Delegate handler)
        {
            if (!_handlers.TryGetValue(type, out var list))
            {
                list = [];
                _handlers[type] = list;
            }

            list.Add(handler);
            return new Subscription(() => list.Remove(handler));
        }

        private sealed class Subscription(Action dispose) : IDisposable
        {
            public void Dispose() => dispose();
        }
    }
}
