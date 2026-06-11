using System.Reflection;
using Audora.Core;
using Audora.Core.Configuration;
using Audora.Core.Enums;
using Audora.Core.Events;
using Audora.Core.Remote;
using Audora.Core.Services;
using Audora.Remote.Dtos;
using Audora.Remote.Sse;
using Audora.TestSupport;
using NSubstitute;

namespace Audora.Remote.Tests;

// SseEventRelay translates in-app bus events into broadcasts. These tests start the relay (so it
// subscribes), publish a domain event on a synchronous bus, and read the resulting SSE frame back
// from a registered connection channel — exercising the full event→manager→channel path.
public class SseEventRelayTests
{
    private readonly IAudioPlayService _audio = Substitute.For<IAudioPlayService>();
    private readonly SyncBus _bus = new();
    private readonly SseConnectionManager _manager;

    public SseEventRelayTests()
    {
        _manager = new SseConnectionManager(
            _audio, [], [], new RemoteApiSettings(), Substitute.For<IAccentColorResolver>());
    }

    // The relay wires its bus subscriptions in ExecuteAsync. BackgroundService.StartAsync does NOT
    // guarantee ExecuteAsync has run before it returns (it only kicks it off), so awaiting StartAsync
    // races the subscription wiring against the publish below. Invoke ExecuteAsync directly so the
    // subscriptions are provably in place before we publish.
    private static readonly MethodInfo ExecuteAsyncMethod =
        typeof(SseEventRelay).GetMethod("ExecuteAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;

    private async Task<SseConnection> StartRelayWithConnectionAsync()
    {
        var relay = new SseEventRelay(_manager, _bus);
        await (Task)ExecuteAsyncMethod.Invoke(relay, [CancellationToken.None])!;
        return _manager.Register();
    }

    [Fact]
    public async Task VolumeChangedEvent_BroadcastsRoundedVolume()
    {
        // Arrange
        var connection = await StartRelayWithConnectionAsync();

        // Act
        _bus.Publish(new VolumeChangedEvent(0.42f, true));

        // Assert
        Assert.True(connection.Reader.TryRead(out var message));
        Assert.Equal(SseEvents.VolumeChanged, message.EventName);
        var dto = RemoteJson.Deserialize<VolumeStateDto>(message.Json);
        Assert.Equal(42, dto.Volume);
        Assert.True(dto.IsMuted);
    }

    [Fact]
    public async Task StateChangedEvent_BroadcastsPlaybackState()
    {
        // Arrange
        var connection = await StartRelayWithConnectionAsync();

        // Act
        _bus.Publish(new MediaPlayerStateChangedEvent(PlayerState.Playing));

        // Assert
        Assert.True(connection.Reader.TryRead(out var message));
        Assert.Equal(SseEvents.PlaybackStateChanged, message.EventName);
        Assert.Contains("Playing", message.Json);
    }

    [Fact]
    public async Task AppModeChangedEvent_BroadcastsLowercasedMode()
    {
        // Arrange
        var connection = await StartRelayWithConnectionAsync();

        // Act
        _bus.Publish(new AppModeChangedEvent(AppMode.Jukebox));

        // Assert
        Assert.True(connection.Reader.TryRead(out var message));
        Assert.Equal(SseEvents.AppModeChanged, message.EventName);
        Assert.Contains("jukebox", message.Json); // lowercased for the web client
    }

    [Fact]
    public async Task TrackChangedEvent_BroadcastsCollectionAndIndex()
    {
        // Arrange
        var connection = await StartRelayWithConnectionAsync();
        var collection = FakeCollection.With(tracks: [new FakeTrack(), new FakeTrack()]);

        // Act
        _bus.Publish(new MediaEngineTrackChangedEvent(collection, 1));

        // Assert
        Assert.True(connection.Reader.TryRead(out var message));
        Assert.Equal(SseEvents.TrackChanged, message.EventName);
        var dto = RemoteJson.Deserialize<TrackChangedDto>(message.Json);
        Assert.Equal(1, dto.TrackIndex);
        Assert.Equal(collection.CollectionId.ToString(), dto.Collection.Id);
    }

    [Fact]
    public async Task CollectionBrowsedEvent_NullCollection_BroadcastsNothing()
    {
        // Arrange
        var connection = await StartRelayWithConnectionAsync();

        // Act
        _bus.Publish(new MediaBrowserTrackCollectionChangedEvent(null));

        // Assert
        Assert.False(connection.Reader.TryRead(out _));
    }
}
