// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Net;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Scrobbling.Plugin.Scrobbling;
using Scrobbling.Plugin.Scrobbling.LastFm;
using Scrobbling.Plugin.Settings;

namespace Scrobbling.Plugin.Tests;

public sealed class LastFmScrobblerTests
{
    private static readonly Listen SampleListen = new(
        TrackName: "Song 2",
        ArtistName: "Blur",
        ReleaseName: "Blur",
        Duration: TimeSpan.FromMinutes(2),
        ListenedAtUtc: new DateTime(2026, 8, 13, 10, 0, 0, DateTimeKind.Utc));

    private static LastFmScrobbler CreateScrobbler(FakeHttpMessageHandler handler, string? sessionKey = "sk-1")
    {
        var config = new ScrobbleConfigState(new ScrobblingSettings
        {
            LastFmEnabled = true,
            LastFmSessionKey = sessionKey
        });
        return new LastFmScrobbler(
            new StubHttpClientFactory(handler),
            new PassThroughRateLimiters(),
            config,
            Substitute.For<ILogger<LastFmScrobbler>>());
    }

    [Fact]
    public async Task SubmitListenAsync_posts_a_signed_track_scrobble_with_the_session_key()
    {
        var handler = FakeHttpMessageHandler.WithStatus(HttpStatusCode.OK, "{\"scrobbles\":{}}");
        var scrobbler = CreateScrobbler(handler);

        var result = await scrobbler.SubmitListenAsync(SampleListen, CancellationToken.None);

        Assert.Equal(ScrobbleResult.Submitted, result);
        var body = handler.LastBody!;
        Assert.Contains("method=track.scrobble", body);
        Assert.Contains("artist=Blur", body);
        Assert.Contains("track=Song+2", body);
        Assert.Contains("sk=sk-1", body);
        Assert.Contains("api_key=", body);
        Assert.Contains("api_sig=", body);
        Assert.Contains("format=json", body);
        // Timestamp is the listen's start time in unix seconds.
        Assert.Contains(
            $"timestamp={new DateTimeOffset(SampleListen.ListenedAtUtc, TimeSpan.Zero).ToUnixTimeSeconds()}",
            body);
    }

    [Fact]
    public async Task SubmitListenAsync_maps_a_retryable_error_code_to_transient()
    {
        // 11 = service offline.
        var scrobbler = CreateScrobbler(
            FakeHttpMessageHandler.WithStatus(HttpStatusCode.OK, "{\"error\":11,\"message\":\"offline\"}"));

        var result = await scrobbler.SubmitListenAsync(SampleListen, CancellationToken.None);

        Assert.Equal(ScrobbleResult.TransientFailure, result);
    }

    [Fact]
    public async Task SubmitListenAsync_maps_an_invalid_session_to_permanent()
    {
        // 9 = invalid session key (needs reconnect) — never improves on retry.
        var scrobbler = CreateScrobbler(
            FakeHttpMessageHandler.WithStatus(HttpStatusCode.Forbidden, "{\"error\":9,\"message\":\"bad sk\"}"));

        var result = await scrobbler.SubmitListenAsync(SampleListen, CancellationToken.None);

        Assert.Equal(ScrobbleResult.PermanentFailure, result);
    }

    [Fact]
    public async Task SubmitListenAsync_without_a_session_key_is_permanent_and_sends_nothing()
    {
        var handler = FakeHttpMessageHandler.WithStatus(HttpStatusCode.OK);
        var scrobbler = CreateScrobbler(handler, sessionKey: null);

        var result = await scrobbler.SubmitListenAsync(SampleListen, CancellationToken.None);

        Assert.Equal(ScrobbleResult.PermanentFailure, result);
        Assert.Equal(0, handler.CallCount);
    }

    [Fact]
    public void Target_is_lastfm()
        => Assert.Equal(ScrobbleTargets.LastFm, CreateScrobbler(FakeHttpMessageHandler.WithStatus(HttpStatusCode.OK)).Target);
}
