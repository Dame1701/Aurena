// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Net;
using Aurena.Core.Services.RateLimiting;

namespace Scrobbling.Plugin.Scrobbling.LastFm;

/// <summary>
///     One place to make a signed Last.fm API call: stamps the app key, signs the parameters, adds the
///     (unsigned) <c>format=json</c>, and POSTs them form-encoded through the shared rate limiter. Shared by
///     the scrobbler and the connect flow. Returns the raw status + body so each caller parses what it needs.
/// </summary>
internal static class LastFmApi
{
    public static Task<LastFmResponse> PostSignedAsync(
        IHttpClientFactory httpClientFactory,
        IRateLimiterRegistry rateLimiters,
        Dictionary<string, string> parameters,
        CancellationToken ct)
    {
        parameters["api_key"] = LastFmCredentials.ApiKey;
        LastFmSignature.Signed(parameters, LastFmCredentials.SharedSecret);
        parameters["format"] = "json";

        return rateLimiters.Get(WellKnownRateLimits.LastFm.Key).ExecuteAsync(async innerCt =>
        {
            var client = httpClientFactory.CreateClient(ScrobbleHttpClient.Name);
            // FormUrlEncodedContent is buffered with an explicit Content-Length — no chunked body.
            using var content = new FormUrlEncodedContent(parameters);
            using var response = await client.PostAsync(LastFmCredentials.ApiRoot, content, innerCt);
            var body = await response.Content.ReadAsStringAsync(innerCt);
            return new LastFmResponse(response.StatusCode, body);
        }, ct);
    }
}

internal readonly record struct LastFmResponse(HttpStatusCode Status, string Body);