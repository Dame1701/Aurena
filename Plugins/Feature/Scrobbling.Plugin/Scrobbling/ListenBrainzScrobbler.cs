// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Aurena.Core.Services.RateLimiting;
using Microsoft.Extensions.Logging;
using Scrobbling.Plugin.Settings;

namespace Scrobbling.Plugin.Scrobbling;

/// <summary>
///     Submits listens to ListenBrainz (or a self-hosted instance). All calls go through the shared
///     <see cref="WellKnownRateLimits.ListenBrainz" /> limiter so bursts stay polite.
/// </summary>
internal sealed class ListenBrainzScrobbler(
    IHttpClientFactory httpClientFactory,
    IRateLimiterRegistry rateLimiters,
    ScrobbleConfigState config,
    ILogger<ListenBrainzScrobbler> logger) : IScrobbler
{
    public string Target => ScrobbleTargets.ListenBrainz;

    public bool IsActive => config.ListenBrainzActive;

    public async Task<ScrobbleResult> SubmitListenAsync(Listen listen, CancellationToken ct)
    {
        var token = config.ListenBrainzToken;
        if (string.IsNullOrWhiteSpace(token))
        {
            // No credential to submit with — permanent from this attempt's point of view (the flush loop
            // only runs while a token is present, so this is a defensive guard, not a hot path).
            return ScrobbleResult.PermanentFailure;
        }

        var request = BuildRequest("single", listen, true);

        try
        {
            using var response = await PostAsync("submit-listens", token, request, ct);
            if (response.IsSuccessStatusCode)
            {
                return ScrobbleResult.Submitted;
            }

            // ListenBrainz returns a descriptive JSON error on rejection; surface it so a failure explains
            // itself rather than just the bare status code.
            var body = await response.Content.ReadAsStringAsync(ct);
            if (IsPermanent(response.StatusCode))
            {
                logger.LogWarning("ListenBrainz rejected a listen ({Status}): {Body}", response.StatusCode, body);
                return ScrobbleResult.PermanentFailure;
            }

            logger.LogInformation("ListenBrainz submit failed transiently ({Status}): {Body}", response.StatusCode, body);
            return ScrobbleResult.TransientFailure;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogInformation(ex, "ListenBrainz submit failed transiently; will retry.");
            return ScrobbleResult.TransientFailure;
        }
    }

    public async Task UpdatePlayingNowAsync(Listen listen, CancellationToken ct)
    {
        var token = config.ListenBrainzToken;
        if (string.IsNullOrWhiteSpace(token))
        {
            return;
        }

        var request = BuildRequest("playing_now", listen, false);

        try
        {
            using var response = await PostAsync("submit-listens", token, request, ct);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogDebug("ListenBrainz playing_now returned {Status}; ignoring (ephemeral).",
                    response.StatusCode);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // "Now playing" is best-effort; nothing to retry.
            logger.LogDebug(ex, "ListenBrainz playing_now failed; ignoring (ephemeral).");
        }
    }

    public async Task<string?> ValidateTokenAsync(string token, string apiRoot, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        var root = string.IsNullOrWhiteSpace(apiRoot) ? ScrobblingSettings.DefaultApiRoot : apiRoot;

        try
        {
            var payload = await rateLimiters.Get(WellKnownRateLimits.ListenBrainz.Key).ExecuteAsync(async innerCt =>
            {
                var client = httpClientFactory.CreateClient(ScrobbleHttpClient.Name);
                using var message = new HttpRequestMessage(HttpMethod.Get, Url(root, "validate-token"));
                message.Headers.Authorization = new AuthenticationHeaderValue("Token", token);
                using var response = await client.SendAsync(message, innerCt);
                if (!response.IsSuccessStatusCode)
                {
                    return null;
                }

                await using var stream = await response.Content.ReadAsStreamAsync(innerCt);
                return await JsonSerializer.DeserializeAsync(
                    stream, ScrobblingJsonContext.Default.ValidateTokenResponse, innerCt);
            }, ct);

            return payload is { Valid: true } ? payload.UserName : null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogDebug(ex, "ListenBrainz token validation failed.");
            return null;
        }
    }

    private Task<HttpResponseMessage> PostAsync(string path, string token, SubmitListensRequest request,
        CancellationToken ct)
        => rateLimiters.Get(WellKnownRateLimits.ListenBrainz.Key).ExecuteAsync(innerCt =>
        {
            var client = httpClientFactory.CreateClient(ScrobbleHttpClient.Name);

            // Serialise up front into a buffered StringContent (not JsonContent) so the request carries an
            // explicit Content-Length. JsonContent streams lazily with chunked transfer-encoding, which the
            // ListenBrainz server stack reads as a zero-length body — a 400 "empty document".
            var json = JsonSerializer.Serialize(request, ScrobblingJsonContext.Default.SubmitListensRequest);
            var message = new HttpRequestMessage(HttpMethod.Post, Url(config.ListenBrainzApiRoot, path))
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
            message.Headers.Authorization = new AuthenticationHeaderValue("Token", token);
            return client.SendAsync(message, innerCt);
        }, ct);

    private static SubmitListensRequest BuildRequest(string listenType, Listen listen, bool includeTimestamp)
        => new()
        {
            ListenType = listenType,
            Payload =
            [
                new ListenPayload
                {
                    ListenedAt = includeTimestamp
                        ? new DateTimeOffset(listen.ListenedAtUtc, TimeSpan.Zero).ToUnixTimeSeconds()
                        : null,
                    TrackMetadata = new TrackMetadata
                    {
                        TrackName = listen.TrackName,
                        ArtistName = listen.ArtistName,
                        ReleaseName = string.IsNullOrWhiteSpace(listen.ReleaseName) ? null : listen.ReleaseName,
                        AdditionalInfo = new AdditionalInfo
                        {
                            DurationMs = listen.Duration > TimeSpan.Zero
                                ? (long)listen.Duration.TotalMilliseconds
                                : null
                        }
                    }
                }
            ]
        };

    // 401/403 = bad token; 400 = malformed payload. None of these improve on retry.
    private static bool IsPermanent(HttpStatusCode status)
        => status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.BadRequest;

    private static string Url(string apiRoot, string path) => $"{apiRoot.TrimEnd('/')}/1/{path}";
}