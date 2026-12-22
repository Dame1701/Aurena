// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using Aurena.Core.Services.RateLimiting;
using Microsoft.Extensions.Logging;

namespace Scrobbling.Plugin.Scrobbling.LastFm;

/// <summary>
///     Submits listens to Last.fm via <c>track.scrobble</c> (and <c>track.updateNowPlaying</c>), signed with
///     the per-user session key obtained by <see cref="LastFmConnector" />.
/// </summary>
internal sealed class LastFmScrobbler(
    IHttpClientFactory httpClientFactory,
    IRateLimiterRegistry rateLimiters,
    ScrobbleConfigState config,
    ILogger<LastFmScrobbler> logger) : IScrobbler
{
    // Last.fm error codes that are worth retrying; everything else (bad session key, auth, signature,
    // suspended) will never improve on retry and is dead-lettered.
    private static readonly HashSet<int> TransientErrors = [11, 16, 29];

    public string Target => ScrobbleTargets.LastFm;

    public bool IsActive => config.LastFmActive;

    public async Task<ScrobbleResult> SubmitListenAsync(Listen listen, CancellationToken ct)
    {
        var sessionKey = config.LastFmSessionKey;
        if (string.IsNullOrWhiteSpace(sessionKey))
        {
            return ScrobbleResult.PermanentFailure;
        }

        var parameters = new Dictionary<string, string>
        {
            ["method"] = "track.scrobble",
            ["artist"] = listen.ArtistName,
            ["track"] = listen.TrackName,
            ["timestamp"] = new DateTimeOffset(listen.ListenedAtUtc, TimeSpan.Zero).ToUnixTimeSeconds()
                .ToString(),
            ["sk"] = sessionKey
        };
        AddOptional(parameters, listen);

        try
        {
            var response = await LastFmApi.PostSignedAsync(httpClientFactory, rateLimiters, parameters, ct);
            return Interpret(response, "scrobble");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogInformation(ex, "Last.fm scrobble failed transiently; will retry.");
            return ScrobbleResult.TransientFailure;
        }
    }

    public async Task UpdatePlayingNowAsync(Listen listen, CancellationToken ct)
    {
        var sessionKey = config.LastFmSessionKey;
        if (string.IsNullOrWhiteSpace(sessionKey))
        {
            return;
        }

        var parameters = new Dictionary<string, string>
        {
            ["method"] = "track.updateNowPlaying",
            ["artist"] = listen.ArtistName,
            ["track"] = listen.TrackName,
            ["sk"] = sessionKey
        };
        AddOptional(parameters, listen);

        try
        {
            await LastFmApi.PostSignedAsync(httpClientFactory, rateLimiters, parameters, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // "Now playing" is best-effort; nothing to retry.
            logger.LogDebug(ex, "Last.fm updateNowPlaying failed; ignoring (ephemeral).");
        }
    }

    private static void AddOptional(Dictionary<string, string> parameters, Listen listen)
    {
        if (!string.IsNullOrWhiteSpace(listen.ReleaseName))
        {
            parameters["album"] = listen.ReleaseName;
        }

        if (listen.Duration > TimeSpan.Zero)
        {
            parameters["duration"] = ((long)listen.Duration.TotalSeconds).ToString();
        }
    }

    // Last.fm reports failures as an { "error": N, "message": "…" } body, sometimes even with a 200. Read the
    // error code (if any) and map it; absent an error on a successful response, the scrobble was accepted.
    private ScrobbleResult Interpret(LastFmResponse response, string action)
    {
        var error = TryReadError(response.Body);
        if (error is null)
        {
            return (int)response.Status is >= 200 and < 300
                ? ScrobbleResult.Submitted
                : ScrobbleResult.TransientFailure;
        }

        if (TransientErrors.Contains(error.Value))
        {
            logger.LogInformation("Last.fm {Action} failed transiently (error {Code}); will retry.", action,
                error.Value);
            return ScrobbleResult.TransientFailure;
        }

        logger.LogWarning("Last.fm {Action} rejected (error {Code}): {Body}", action, error.Value, response.Body);
        return ScrobbleResult.PermanentFailure;
    }

    private static int? TryReadError(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.TryGetProperty("error", out var error) && error.TryGetInt32(out var code)
                ? code
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}