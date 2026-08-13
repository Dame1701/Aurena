// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Scrobbling.Plugin.Scrobbling;
using Scrobbling.Plugin.Settings;

namespace Scrobbling.Plugin.Tests;

public sealed class ListenBrainzScrobblerTests
{
    private static readonly Listen SampleListen = new(
        TrackName: "Windowlicker",
        ArtistName: "Aphex Twin",
        ReleaseName: "Windowlicker",
        Duration: TimeSpan.FromMinutes(6),
        ListenedAtUtc: new DateTime(2026, 8, 13, 10, 0, 0, DateTimeKind.Utc));

    private static ListenBrainzScrobbler CreateScrobbler(FakeHttpMessageHandler handler, string? token = "tok-123")
    {
        var config = new ScrobbleConfigState(new ScrobblingSettings
        {
            ListenBrainzEnabled = true,
            ListenBrainzToken = token
        });
        return new ListenBrainzScrobbler(
            new StubHttpClientFactory(handler),
            new PassThroughRateLimiters(),
            config,
            Substitute.For<ILogger<ListenBrainzScrobbler>>());
    }

    [Fact]
    public async Task SubmitListenAsync_posts_a_single_listen_with_token_and_metadata()
    {
        var handler = FakeHttpMessageHandler.WithStatus(HttpStatusCode.OK, "{\"status\":\"ok\"}");
        var scrobbler = CreateScrobbler(handler);

        var result = await scrobbler.SubmitListenAsync(SampleListen, CancellationToken.None);

        Assert.Equal(ScrobbleResult.Submitted, result);
        Assert.EndsWith("/1/submit-listens", handler.LastRequest!.RequestUri!.AbsoluteUri);
        Assert.Equal("Token", handler.LastRequest.Headers.Authorization!.Scheme);
        Assert.Equal("tok-123", handler.LastRequest.Headers.Authorization.Parameter);

        // The body must go up buffered with an explicit Content-Length — a chunked (lazy JsonContent) body
        // is read as an empty document by the ListenBrainz server stack. Guards that regression.
        Assert.NotNull(handler.LastRequest.Content!.Headers.ContentLength);
        Assert.Equal("application/json", handler.LastRequest.Content.Headers.ContentType!.MediaType);

        using var doc = JsonDocument.Parse(handler.LastBody!);
        var root = doc.RootElement;
        Assert.Equal("single", root.GetProperty("listen_type").GetString());
        var meta = root.GetProperty("payload")[0];
        Assert.Equal(
            new DateTimeOffset(SampleListen.ListenedAtUtc, TimeSpan.Zero).ToUnixTimeSeconds(),
            meta.GetProperty("listened_at").GetInt64());
        Assert.Equal("Windowlicker", meta.GetProperty("track_metadata").GetProperty("track_name").GetString());
        Assert.Equal("Aphex Twin", meta.GetProperty("track_metadata").GetProperty("artist_name").GetString());
    }

    [Fact]
    public async Task SubmitListenAsync_maps_server_error_to_transient_failure()
    {
        var scrobbler = CreateScrobbler(FakeHttpMessageHandler.WithStatus(HttpStatusCode.ServiceUnavailable));

        var result = await scrobbler.SubmitListenAsync(SampleListen, CancellationToken.None);

        Assert.Equal(ScrobbleResult.TransientFailure, result);
    }

    [Fact]
    public async Task SubmitListenAsync_maps_unauthorized_to_permanent_failure()
    {
        var scrobbler = CreateScrobbler(FakeHttpMessageHandler.WithStatus(HttpStatusCode.Unauthorized));

        var result = await scrobbler.SubmitListenAsync(SampleListen, CancellationToken.None);

        Assert.Equal(ScrobbleResult.PermanentFailure, result);
    }

    [Fact]
    public async Task UpdatePlayingNowAsync_omits_the_timestamp()
    {
        var handler = FakeHttpMessageHandler.WithStatus(HttpStatusCode.OK, "{\"status\":\"ok\"}");
        var scrobbler = CreateScrobbler(handler);

        await scrobbler.UpdatePlayingNowAsync(SampleListen, CancellationToken.None);

        using var doc = JsonDocument.Parse(handler.LastBody!);
        var root = doc.RootElement;
        Assert.Equal("playing_now", root.GetProperty("listen_type").GetString());
        Assert.False(root.GetProperty("payload")[0].TryGetProperty("listened_at", out _));
    }

    [Fact]
    public async Task ValidateTokenAsync_returns_the_resolved_user_name()
    {
        var handler = FakeHttpMessageHandler.WithStatus(
            HttpStatusCode.OK, "{\"valid\":true,\"user_name\":\"damien\"}");
        var scrobbler = CreateScrobbler(handler);

        var user = await scrobbler.ValidateTokenAsync("tok-123", "https://api.listenbrainz.org", CancellationToken.None);

        Assert.Equal("damien", user);
    }

    [Fact]
    public async Task ValidateTokenAsync_returns_null_without_a_token()
    {
        var handler = FakeHttpMessageHandler.WithStatus(HttpStatusCode.OK);
        var scrobbler = CreateScrobbler(handler, token: null);

        var user = await scrobbler.ValidateTokenAsync("", "https://api.listenbrainz.org", CancellationToken.None);

        Assert.Null(user);
        Assert.Equal(0, handler.CallCount);
    }
}
