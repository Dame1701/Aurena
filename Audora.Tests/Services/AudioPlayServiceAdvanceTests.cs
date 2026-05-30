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

// Characterization tests pinning the CURRENT track-advance behaviour of AudioPlayService,
// across the two divergent paths (natural finish vs crossfade) that the single-transition
// refactor will unify. See memory single_transition_pipeline_plan.md.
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

    // Drives the service into "currently playing index N of collection", then resets the
    // recorded engine calls / published events so the test asserts only on the action under test.
    private AudioPlayService StartPlaying(TrackCollection collection, int index, Random? random = null)
    {
        var service = CreateService(random);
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

    // ── Natural finish, built-in modes ──────────────────────────────────────

    [Fact]
    public void Finish_Normal_AdvancesToNextIndex()
    {
        var (collection, tracks) = Collection();
        var service = StartPlaying(collection, 0);
        service.TrackPlayMode = TrackPlayMode.Normal;

        _bus.Publish(new MediaEngineTrackPlaybackFinishedEvent(tracks[0].Id));

        Assert.Equal(1, service.PlayingTrackIndex);
        _engine.Received().Load(tracks[1]);
        Assert.True(PublishedTrackChanged(1));
    }

    [Fact]
    public void Finish_Normal_AtLastTrackWrapsToFirst()
    {
        var (collection, tracks) = Collection();
        var service = StartPlaying(collection, 2);
        service.TrackPlayMode = TrackPlayMode.Normal;

        _bus.Publish(new MediaEngineTrackPlaybackFinishedEvent(tracks[2].Id));

        Assert.Equal(0, service.PlayingTrackIndex);
        _engine.Received().Load(tracks[0]);
    }

    [Fact]
    public void Finish_Repeat_StaysOnTrackAndDoesNotReload()
    {
        var (collection, tracks) = Collection();
        var service = StartPlaying(collection, 1);
        service.TrackPlayMode = TrackPlayMode.Repeat;

        _bus.Publish(new MediaEngineTrackPlaybackFinishedEvent(tracks[1].Id));

        Assert.Equal(1, service.PlayingTrackIndex);
        _engine.DidNotReceive().Load(Arg.Any<ITrack>());
        Assert.True(PublishedTrackChanged(1));
    }

    [Fact]
    public void Finish_Shuffle_AdvancesToSeededDeterministicTrack()
    {
        const int seed = 12345;
        var (collection, tracks) = Collection();
        var service = StartPlaying(collection, 0, new Random(seed));
        service.TrackPlayMode = TrackPlayMode.Shuffle;

        _bus.Publish(new MediaEngineTrackPlaybackFinishedEvent(tracks[0].Id));

        var expected = SeededShuffleOrder(seed, tracks.Length)[0];
        Assert.Equal(expected, service.PlayingTrackIndex);
        _engine.Received().Load(tracks[expected]);
    }

    [Fact]
    public void Finish_Shuffle_VisitsEveryTrackOnceBeforeRepeating()
    {
        const int seed = 999;
        var (collection, tracks) = Collection();
        var service = StartPlaying(collection, 0, new Random(seed));
        service.TrackPlayMode = TrackPlayMode.Shuffle;

        var visited = new List<int>();
        for (var i = 0; i < tracks.Length; i++)
        {
            _bus.Publish(new MediaEngineTrackPlaybackFinishedEvent(tracks[service.PlayingTrackIndex].Id));
            visited.Add(service.PlayingTrackIndex);
        }

        Assert.Equal(SeededShuffleOrder(seed, tracks.Length), visited);
        Assert.Equal(tracks.Length, visited.Distinct().Count());
    }

    [Fact]
    public void Crossfade_Shuffle_DequeuesThePeekedEntryExactlyOnce()
    {
        const int seed = 77;
        _crossfade.Enabled = true;
        var (collection, tracks) = Collection();
        var service = CreateService(new Random(seed));
        service.TrackPlayMode = TrackPlayMode.Shuffle;

        // MediaTrackChanged → PreloadNextForCrossfade peeks the shuffle queue (no consume).
        _bus.Publish(new MediaEngineTrackChangedEvent(collection, 0));
        _bus.Published.Clear();

        _bus.Publish(new CrossfadeStartedEvent()); // OnCrossfadeStarted dequeues the peeked entry

        var expected = SeededShuffleOrder(seed, tracks.Length)[0];
        Assert.Equal(expected, service.PlayingTrackIndex);
        Assert.True(PublishedTrackChanged(expected));
    }

    // ── Natural finish, provider (jukebox / playlist) ───────────────────────

    [Fact]
    public void Finish_Provider_AdvancesToProviderTrackAndInvokesCallbackOnce()
    {
        var (collection, tracks) = Collection();
        var service = StartPlaying(collection, 0);
        var advanced = 0;
        service.TrackAdvancedByProvider = () => advanced++;
        service.NextTrackProvider = () => tracks[2];

        _bus.Publish(new MediaEngineTrackPlaybackFinishedEvent(tracks[0].Id));

        Assert.Equal(2, service.PlayingTrackIndex);
        _engine.Received().Load(tracks[2]);
        Assert.Equal(1, advanced);
        Assert.True(PublishedTrackChanged(2));
    }

    [Fact]
    public void Finish_Provider_ReturningNullStopsPlayback()
    {
        var (collection, tracks) = Collection();
        var service = StartPlaying(collection, 0);
        var advanced = 0;
        service.TrackAdvancedByProvider = () => advanced++;
        service.NextTrackProvider = () => null;

        _bus.Publish(new MediaEngineTrackPlaybackFinishedEvent(tracks[0].Id));

        Assert.Null(service.PlayingTrackCollection);
        Assert.Equal(1, advanced);
        _engine.Received().Stop();
        Assert.True(PublishedTrackChanged(-1));
    }

    // ── Crossfade path ──────────────────────────────────────────────────────

    [Fact]
    public void Crossfade_BuiltIn_AdvancesToPreloadedNextIndex()
    {
        _crossfade.Enabled = true;
        var (collection, _) = Collection();
        var service = StartPlaying(collection, 0);
        service.TrackPlayMode = TrackPlayMode.Normal;

        _bus.Publish(new CrossfadeStartedEvent());

        Assert.Equal(1, service.PlayingTrackIndex);
        Assert.True(PublishedTrackChanged(1));
    }

    [Fact]
    public void Crossfade_Provider_AdvancesToPendingAndInvokesCallback()
    {
        _crossfade.Enabled = true;
        var (collection, tracks) = Collection();
        var service = CreateService();
        service.NextTrackProvider = () => tracks[2];
        var advanced = 0;
        service.TrackAdvancedByProvider = () => advanced++;

        // MediaTrackChanged preloads _pendingNextTrack via the provider (peek, no callback yet).
        _bus.Publish(new MediaEngineTrackChangedEvent(collection, 0));
        _bus.Published.Clear();

        _bus.Publish(new CrossfadeStartedEvent());

        Assert.Equal(2, service.PlayingTrackIndex);
        Assert.Equal(1, advanced);
        Assert.True(PublishedTrackChanged(2));
    }

    [Fact]
    public void CrossfadeTrackAdvanced_PreloadsTheFollowingTrack()
    {
        _crossfade.Enabled = true;
        var (collection, tracks) = Collection();
        var service = StartPlaying(collection, 0);
        service.TrackPlayMode = TrackPlayMode.Normal;
        _bus.Publish(new CrossfadeStartedEvent()); // now playing index 1
        _engine.ClearReceivedCalls();

        _bus.Publish(new CrossfadeTrackAdvancedEvent());

        _engine.Received().PreloadNextTrack(tracks[2]);
    }

    // ── Explicit skip ───────────────────────────────────────────────────────

    [Fact]
    public void SkipNext_AdvancesToNextIndex()
    {
        var (collection, tracks) = Collection();
        var service = StartPlaying(collection, 0);

        service.SkipNextTrack();

        Assert.Equal(1, service.PlayingTrackIndex);
        _engine.Received().Load(tracks[1]);
    }

    [Fact]
    public void SkipPrevious_AtFirstTrackWrapsToLast()
    {
        var (collection, tracks) = Collection();
        var service = StartPlaying(collection, 0);

        service.SkipPreviousTrack();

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
