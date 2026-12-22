// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio;
using Aurena.Audio.Playback;
using Aurena.Core.Abstractions;
using Aurena.Core.Configuration;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.Services;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.MessageBus;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Aurena.Tests.Services;

// Switching tracks faster than one can be resolved used to queue every request behind the slow one and
// then load them all in turn the moment it cleared — audibly ripping through every track the user had
// skipped past. PublishTrackChange is published latest-wins, so a superseded request is dropped instead.
// These run against the real MemoryMessageBus: the behaviour lives in its per-subscriber queue, which the
// synchronous test bus does not model.
public class AudioPlayServiceTrackChangeCoalescingTests : IDisposable
{
    private readonly MemoryMessageBus _bus = new(NullLogger<MemoryMessageBus>.Instance);
    private readonly CrossfadeSettings _crossfade = new();
    private readonly IMediaPlayerEngine _engine = Substitute.For<IMediaPlayerEngine>();
    private readonly List<ITrack> _loaded = [];
    private readonly BlockingTrackSource _trackSource = new();

    public AudioPlayServiceTrackChangeCoalescingTests()
    {
        // Recorded here rather than read back off the substitute: the bus records Load from its own
        // thread while the test thread reads, and NSubstitute's call list is not safe for that.
        _engine.When(engine => engine.Load(Arg.Any<ITrack>())).Do(call =>
        {
            lock (_loaded)
            {
                _loaded.Add((ITrack)call[0]);
            }
        });
    }

    public void Dispose()
    {
        _trackSource.Release();
        _bus.Dispose();
    }

    [Fact]
    public async Task PublishTrackChange_WhenSwitchingFasterThanATrackResolves_LoadsOnlyTheNewestRequest()
    {
        // Arrange
        var (collection, tracks) = UnresolvedCollection();
        _ = CreateService();

        // Act
        _bus.PublishTrackChange(collection, 0);
        await WaitUntilAsync(() => _trackSource.ResolveCount >= 1);

        _bus.PublishTrackChange(collection, 1);
        _bus.PublishTrackChange(collection, 2);
        _trackSource.Release();

        await WaitUntilAsync(() => LoadedTracks().Length >= 2);
        await Task.Delay(200);

        // Assert
        var loaded = LoadedTracks();
        Assert.Equal(2, loaded.Length);
        Assert.Equal(tracks[0].Name, loaded[0].Name);
        Assert.Equal(tracks[2].Name, loaded[1].Name);
    }

    [Fact]
    public async Task PublishTrackChange_WhenEachRequestResolvesBeforeTheNext_LoadsEveryRequest()
    {
        // Arrange
        var (collection, tracks) = UnresolvedCollection();
        _ = CreateService();
        _trackSource.Release();

        // Act
        _bus.PublishTrackChange(collection, 0);
        await WaitUntilAsync(() => LoadedTracks().Length == 1);
        _bus.PublishTrackChange(collection, 2);
        await WaitUntilAsync(() => LoadedTracks().Length == 2);

        // Assert
        var loaded = LoadedTracks();
        Assert.Equal(tracks[0].Name, loaded[0].Name);
        Assert.Equal(tracks[2].Name, loaded[1].Name);
    }

    private AudioPlayService CreateService()
        => new(_bus, _engine, [_trackSource], _crossfade, new PlaybackModeSettings
        {
            Loop = LoopMode.All
        }, new PlayQueueService(_bus),
            new OutputVolumeController(_engine, new NullOutputDeviceVolume(), new AudioOutputSettings()),
            NullLogger<AudioPlayService>.Instance);

    // Path-less tracks, so loading one must go through ITrackSource.ResolveAsync — the slow remote
    // resolve that makes the queue back up in the first place.
    private static (TrackCollection Collection, ITrack[] Tracks) UnresolvedCollection()
    {
        var tracks = Enumerable.Range(0, 3)
            .Select(i => SharedTestData.Track(index: i, name: $"t{i}", filePath: string.Empty))
            .ToArray();
        var collection = new TrackCollection
        {
            CollectionId = Guid.NewGuid(),
            OrderedTracks = [.. tracks]
        };
        return (collection, tracks);
    }

    private ITrack[] LoadedTracks()
    {
        lock (_loaded)
        {
            return [.. _loaded];
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(10);
        }

        Assert.Fail("Timed out waiting for the expected playback activity.");
    }

    // Stands in for a remote track source whose resolve is slow: every call waits on the gate until the
    // test releases it, which is what forces the track-change requests to queue.
    private sealed class BlockingTrackSource : ITrackSource
    {
        private readonly TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _resolveCount;

        public int ResolveCount => Volatile.Read(ref _resolveCount);

        public SourceId SourceId => SharedTestData.Source;

        public async Task<ITrack?> ResolveAsync(string trackId)
        {
            Interlocked.Increment(ref _resolveCount);
            await _gate.Task;
            return null;
        }

        public void Release()
        {
            _gate.TrySetResult();
        }
    }
}