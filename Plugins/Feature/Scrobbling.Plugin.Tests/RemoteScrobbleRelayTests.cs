// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.Core.TypedIds;
using Aurena.Testing;
using Scrobbling.Plugin.Scrobbling;
using Scrobbling.Plugin.Settings;

namespace Scrobbling.Plugin.Tests;

public sealed class RemoteScrobbleRelayTests
{
    private static readonly DateTime PlayedAt = new(2026, 8, 13, 9, 0, 0, DateTimeKind.Utc);

    private readonly SyncBus _bus = new();
    private readonly FakeScrobbleQueue _queue = new();

    private void StartRelay(bool enabled = true, string? token = "tok")
    {
        var config = new ScrobbleConfigState(new ScrobblingSettings
        {
            ListenBrainzEnabled = enabled,
            ListenBrainzToken = token
        });
        new RemoteScrobbleRelay(_bus, _queue, config).StartAsync(CancellationToken.None).GetAwaiter().GetResult();
    }

    private static RemotePlaybackScrobbledEvent Scrobbled(string track = "Windowlicker", string artist = "Aphex Twin")
        => new(SharedTestData.Source, TrackId.Generate(), track, artist, "Windowlicker EP",
            TimeSpan.FromMinutes(6), PlayedAt);

    [Fact]
    public void Enqueues_a_listen_for_a_remote_scrobble()
    {
        StartRelay();

        _bus.Publish(Scrobbled());

        var listen = Assert.Single(_queue.Enqueued);
        Assert.Equal("Windowlicker", listen.TrackName);
        Assert.Equal("Aphex Twin", listen.ArtistName);
        Assert.Equal("Windowlicker EP", listen.ReleaseName);
        Assert.Equal(PlayedAt, listen.ListenedAtUtc);
    }

    [Fact]
    public void Ignores_remote_scrobbles_when_disabled()
    {
        StartRelay(enabled: false);

        _bus.Publish(Scrobbled());

        Assert.Empty(_queue.Enqueued);
    }

    [Fact]
    public void Ignores_a_remote_scrobble_missing_its_artist()
    {
        StartRelay();

        _bus.Publish(Scrobbled(artist: ""));

        Assert.Empty(_queue.Enqueued);
    }
}