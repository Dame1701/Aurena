// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reflection;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Remote;
using Aurena.Core.Shell;
using Aurena.Testing;
using NSubstitute;
using RemoteWeb.Plugin.Dtos;
using RemoteWeb.Plugin.Sse;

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
            _audio, [], [], new RemoteWebShellState(), Substitute.For<IAccentColourResolver>());
    }

    private async Task<SseConnection> StartRelayWithConnectionAsync()
    {
        var relay = new SseEventRelay(_manager, _bus, _audio);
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
    public async Task PlayingCollectionRefreshed_ForThePlayingCollection_RebroadcastsTrackChanged()
    {
        // Arrange — a collection is playing; the same collection's track set then changes in place (e.g.
        // the retro min-subsong-duration filter is applied), which must push a fresh list to web clients.
        var collection = SharedTestData.Album(tracks: [SharedTestData.Track(), SharedTestData.Track()]);
        _audio.PlayingTrackCollection.Returns(collection);
        _audio.PlayingTrackIndex.Returns(1);
        var connection = await StartRelayWithConnectionAsync();

        // Act
        _bus.PublishCollectionRefresh(collection);

        // Assert — same frame shape a reconnecting client gets from the initial snapshot: the playing
        // collection and its current index, so the track list updates live without a page reload.
        Assert.True(connection.Reader.TryRead(out var message));
        Assert.Equal(SseEvents.TrackChanged, message.EventName);
        var dto = RemoteWebJson.Deserialize<TrackChangedDto>(message.Json);
        Assert.Equal(1, dto.TrackIndex);
        Assert.Equal(collection.CollectionId.ToString(), dto.Collection.Id);
    }

    [Fact]
    public async Task PlayingCollectionRefreshed_ForADifferentCollection_BroadcastsNothing()
    {
        // Arrange — a refresh for a collection that is not the one playing (the audio service ignores it
        // too); the relay must not push a stale list over the actually-playing one.
        var playing = SharedTestData.Album(tracks: [SharedTestData.Track()]);
        var other = SharedTestData.Album(tracks: [SharedTestData.Track()]);
        _audio.PlayingTrackCollection.Returns(playing);
        var connection = await StartRelayWithConnectionAsync();

        // Act
        _bus.PublishCollectionRefresh(other);

        // Assert
        Assert.False(connection.Reader.TryRead(out _));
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

    // A stand-in shell mode (the test project does not reference any plugin that defines one).
    private sealed record TestShellMode(string ModeId) : ShellMode
    {
        public override string Id => ModeId;
    }
}