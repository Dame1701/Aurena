using System.Reflection;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Remote;
using Aurena.Core.Shell;
using RemoteWeb.Plugin.Dtos;
using RemoteWeb.Plugin.Sse;
using Aurena.Testing;
using NSubstitute;

namespace RemoteWeb.Plugin.Tests;

// SseEventRelay translates in-app bus events into broadcasts. These tests start the relay (so it
// subscribes), publish a domain event on a synchronous bus, and read the resulting SSE frame back
// from a registered connection channel — exercising the full event→manager→channel path.
public class SseEventRelayTests
{
    // The relay wires its bus subscriptions in ExecuteAsync. BackgroundService.StartAsync does NOT
    // guarantee ExecuteAsync has run before it returns (it only kicks it off), so awaiting StartAsync
    // races the subscription wiring against the publish below. Invoke ExecuteAsync directly so the
    // subscriptions are provably in place before we publish.
    private static readonly MethodInfo ExecuteAsyncMethod =
        typeof(SseEventRelay).GetMethod("ExecuteAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;

    private readonly IAudioPlayService _audio = Substitute.For<IAudioPlayService>();
    private readonly SyncBus _bus = new();
    private readonly SseConnectionManager _manager;

    public SseEventRelayTests()
    {
        _manager = new SseConnectionManager(
            _audio, [], [], new RemoteWebShellState(), Substitute.For<IAccentColorResolver>());
    }

    // A stand-in shell mode (the test project does not reference any plugin that defines one).
    private sealed record TestShellMode(string ModeId) : ShellMode
    {
        public override string Id => ModeId;
    }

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
        var dto = RemoteWebJson.Deserialize<VolumeStateDto>(message.Json);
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
    public async Task ShellModeChangedEvent_BroadcastsModeId()
    {
        // Arrange
        var connection = await StartRelayWithConnectionAsync();

        // Act
        _bus.Publish(new ShellModeChangedEvent(new TestShellMode("jukebox")));

        // Assert
        Assert.True(connection.Reader.TryRead(out var message));
        Assert.Equal(SseEvents.AppModeChanged, message.EventName);
        Assert.Contains("jukebox", message.Json); // the opaque mode id sent to the web client
    }

    [Fact]
    public async Task TrackChangedEvent_BroadcastsCollectionAndIndex()
    {
        // Arrange
        var connection = await StartRelayWithConnectionAsync();
        var collection = SharedTestData.Album(tracks: [SharedTestData.Track(), SharedTestData.Track()]);

        // Act
        _bus.PublishTrackChange(collection, 1);

        // Assert
        Assert.True(connection.Reader.TryRead(out var message));
        Assert.Equal(SseEvents.TrackChanged, message.EventName);
        var dto = RemoteWebJson.Deserialize<TrackChangedDto>(message.Json);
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