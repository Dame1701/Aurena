// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Aurena.Core.Services.RateLimiting;
using Microsoft.Extensions.Logging;

namespace Albums.Plugin.Metadata;

internal interface IAcoustIdClient
{
    Task<IReadOnlyList<AcoustIdMatch>> LookupAsync(string apiKey, string fingerprint, double duration,
        CancellationToken ct = default);
}

internal class AcoustIdClient(
    IHttpClientFactory httpClientFactory,
    IRateLimiterRegistry rateLimiters,
    ILogger<AcoustIdClient> logger) : IAcoustIdClient
{
    private const string LookupUrl = "https://api.acoustid.org/v2/lookup";

    public async Task<IReadOnlyList<AcoustIdMatch>> LookupAsync(
        string apiKey, string fingerprint, double duration, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            logger.LogWarning("AcoustID API key is not configured");
            return [];
        }

        try
        {
            var client = httpClientFactory.CreateClient("AcoustID");
            var content = new FormUrlEncodedContent([
                new KeyValuePair<string, string>("client", apiKey.Trim()),
                new KeyValuePair<string, string>("meta", "recordings"),
                new KeyValuePair<string, string>("duration", ((int)duration).ToString()),
                new KeyValuePair<string, string>("fingerprint", fingerprint)
            ]);

            using var response = await rateLimiters.Get(WellKnownRateLimits.AcoustId.Key)
                .ExecuteAsync(token => client.PostAsync(LookupUrl, content, token), ct);
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(ct);
                logger.LogError("AcoustID returned {Status}: {Body}", (int)response.StatusCode, body);
                return [];
            }

            var result = await response.Content.ReadFromJsonAsync(AcoustIdJsonContext.Default.AcoustIdResponseDto, ct);
            if (result?.Status != "ok")
            {
                logger.LogWarning("AcoustID status was not ok: {Status}", result?.Status);
                return [];
            }

            return (result.Results ?? [])
                .SelectMany(r => (r.Recordings ?? [])
                    .Where(rec => !string.IsNullOrEmpty(rec.Id))
                    .Select(rec => new AcoustIdMatch(rec.Id, r.Score)))
                .OrderByDescending(m => m.Score)
                .ToList();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "AcoustID lookup failed");
            return [];
        }
    }

    internal sealed record AcoustIdResponseDto(
        [property: JsonPropertyName("status")] string Status,
        [property: JsonPropertyName("results")]
        List<AcoustIdResultDto>? Results);

    internal sealed record AcoustIdResultDto(
        [property: JsonPropertyName("score")] double Score,
        [property: JsonPropertyName("recordings")]
        List<AcoustIdRecordingDto>? Recordings);

    internal sealed record AcoustIdRecordingDto([property: JsonPropertyName("id")] string Id);
}

internal record AcoustIdMatch(string MbRecordingId, double Score);

[JsonSerializable(typeof(AcoustIdClient.AcoustIdResponseDto))]
internal partial class AcoustIdJsonContext : JsonSerializerContext;