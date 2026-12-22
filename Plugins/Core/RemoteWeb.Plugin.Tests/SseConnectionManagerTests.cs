// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Models;
using Aurena.Core.Remote;
using Aurena.Remote.Sse;
using Aurena.Testing;
using NSubstitute;
using RemoteWeb.Plugin.Dtos;
using RemoteWeb.Plugin.Sse;

namespace RemoteWeb.Plugin.Tests;

// SseConnectionManager tracks live connections, fans broadcasts out to each, and pushes a
// current-state snapshot to a freshly connected client. These tests drive it through registered
// connection channels (broadcast) and a recording sink (snapshot) — no HTTP involved.
public class SseConnectionManagerTests
{
    private readonly IAccentColourResolver _accent = Substitute.For<IAccentColourResolver>();
    private readonly IAudioPlayService _audio = Substitute.For<IAudioPlayService>();
    private readonly RemoteWebShellState _shellState = new();

    private SseConnectionManager CreateManager(params ITrackStore[] stores)
        => new(_audio, stores, [
        ], _shellState, _accent);

    // ── Broadcast fan-out ────────────────────────────────────────────────────────

    [Fact]
    public async Task Broadcast_DeliversMessageToRegisteredConnection()
    {
        // Arrange
        var manager = CreateManager();
        var connection = manager.Register();

        // Act
        await manager.BroadcastAsync("test-event", "{\"x\":1}");

        // Assert
        Assert.True(connection.Reader.TryRead(out var message));
        Assert.Equal("test-event", message.EventName);
        Assert.Equal("{\"x\":1}", message.Json);
    }

    [Fact]
    public async Task Broadcast_FansOutToEveryConnection()
    {
        // Arrange
        var manager = CreateManager();
        var a = manager.Register();
        var b = manager.Register();

        // Act
        await manager.BroadcastAsync("e", "payload");

        // Assert
        Assert.True(a.Reader.TryRead(out _));
        Assert.True(b.Reader.TryRead(out _));
    }

    [Fact]
    public async Task Unregister_CompletesTheChannel_AndStopsDelivery()
    {
        // Arrange
        var manager = CreateManager();
        var connection = manager.Register();

        // Act
        manager.Unregister(connection.Id);
        await manager.BroadcastAsync("e", "payload");

        // Assert — a completed channel yields no further messages.
        Assert.False(connection.Reader.TryRead(out _));
    }

    // ── Snapshot ─────────────────────────────────────────────────────────────────

    [Fact]
    public async Task SendSnapshot_NoPlayingCollection_EmitsStateVolumeModeAndTheme()
    {
        // Arrange
        _audio.PlayingTrackCollection.Returns((TrackCollection?)null);
        _audio.State.Returns(PlayerState.Paused);
        _audio.Volume.Returns(0.5f);
        _audio.IsMuted.Returns(false);
        _shellState.CurrentModeId = "player";
        _accent.GetAccentHex().Returns("#123456");
        var manager = CreateManager();
        var (sink, sent) = TestData.RecordingSink();

        // Act
        await manager.SendSnapshotAsync(sink);

        // Assert
        var events = sent.Select(s => s.EventName).ToList();
        Assert.Equal(
            [SseEvents.PlaybackStateChanged, SseEvents.VolumeChanged, SseEvents.AppModeChanged, SseEvents.ThemeChanged],
            events);
        Assert.DoesNotContain(SseEvents.TrackChanged, events);
    }

    [Fact]
    public async Task SendSnapshot_RoundsVolumeToPercent()
    {
        // Arrange
        _audio.PlayingTrackCollection.Returns((TrackCollection?)null);
        _audio.Volume.Returns(0.736f);
        var manager = CreateManager();
        var (sink, sent) = TestData.RecordingSink();

        // Act
        await manager.SendSnapshotAsync(sink);

        // Assert
        var volumeJson = sent.Single(s => s.EventName == SseEvents.VolumeChanged).Json;
        var dto = RemoteWebJson.Deserialize<VolumeStateDto>(volumeJson);
        Assert.Equal(74, dto.Volume); // 0.736 * 100 → 74
    }

    [Fact]
    public async Task SendSnapshot_WithPlayingCollection_EmitsTrackChangedFirst()
    {
        // Arrange
        var collection = SharedTestData.Album(tracks: [SharedTestData.Track(), SharedTestData.Track()]);
        _audio.PlayingTrackCollection.Returns(collection);
        _audio.PlayingTrackIndex.Returns(1);
        var manager = CreateManager(); // no stores → RefreshAsync returns the same collection
        var (sink, sent) = TestData.RecordingSink();

        // Act
        await manager.SendSnapshotAsync(sink);

        // Assert
        Assert.Equal(SseEvents.TrackChanged, sent[0].EventName);
    }

    // ── Hydration ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Refresh_ReturnsHydratedCollectionFromStore()
    {
        // Arrange
        var summary = SharedTestData.Album("Summary");
        var hydrated = SharedTestData.Album("Hydrated", tracks: [SharedTestData.Track()]);
        var store = Substitute.For<ITrackStore>();
        store.GetHydratedItemAsync(summary.CollectionId).Returns(hydrated);
        var manager = CreateManager(store);

        // Act
        var result = await manager.RefreshAsync(summary);

        // Assert
        Assert.Same(hydrated, result);
    }

    [Fact]
    public async Task Refresh_FallsBackToOriginalWhenNoStoreOwnsIt()
    {
        // Arrange
        var collection = SharedTestData.Album();
        var store = Substitute.For<ITrackStore>();
        store.GetHydratedItemAsync(collection.CollectionId).Returns((TrackCollection?)null);
        var manager = CreateManager(store);

        // Act
        var result = await manager.RefreshAsync(collection);

        // Assert
        Assert.Same(collection, result);
    }

    private static class TestData
    {
        // A substitute sink paired with the ordered list of (event, json) pairs it receives, so the
        // snapshot output can be asserted by index/projection without HTTP.
        public static (IRemoteEventSink Sink, List<(string EventName, string Json)> Sent) RecordingSink()
        {
            var sent = new List<(string EventName, string Json)>();
            var sink = Substitute.For<IRemoteEventSink>();
            sink.WhenForAnyArgs(s => s.SendAsync(default!, default!))
                .Do(ci => sent.Add((ci.ArgAt<string>(0), ci.ArgAt<string>(1))));
            return (sink, sent);
        }
    }
}