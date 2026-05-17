// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Album.Plugin.Metadata;

/// <summary>
/// Looks up MusicBrainz recording IDs from an audio fingerprint using the AcoustID API.
/// </summary>
public class AcoustIdClient(IHttpClientFactory httpClientFactory, ILogger<AcoustIdClient> logger)
{
    private const string LookupUrl = "https://api.acoustid.org/v2/lookup";

    /// <summary>
    /// Submits a fingerprint to AcoustID and returns matching MusicBrainz recording IDs
    /// ordered by score descending. Returns an empty list if the API key is missing,
    /// no match is found, or the call fails.
    /// </summary>
    public async Task<IReadOnlyList<AcoustIdMatch>> LookupAsync(
        string apiKey,
        string fingerprint,
        double duration,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            logger.LogWarning("AcoustID API key is not configured");
            return [];
        }

        try
        {
            var client = httpClientFactory.CreateClient("AcoustID");
            var content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client"] = apiKey.Trim(),
                ["meta"] = "recordings",
                ["duration"] = ((int)duration).ToString(),
                ["fingerprint"] = fingerprint
            });

            using var response = await client.PostAsync(LookupUrl, content, ct);
            var body = await response.Content.ReadAsStringAsync(ct);

            if (!response.IsSuccessStatusCode)
            {
                logger.LogError("AcoustID returned {Status}: {Body}", (int)response.StatusCode, body);
                return [];
            }

            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;

            if (root.GetProperty("status").GetString() != "ok")
            {
                logger.LogWarning("AcoustID status was not ok: {Body}", body);
                return [];
            }

            var matches = new List<AcoustIdMatch>();

            foreach (var result in root.GetProperty("results").EnumerateArray())
            {
                var score = result.GetProperty("score").GetDouble();
                if (!result.TryGetProperty("recordings", out var recordings))
                {
                    continue;
                }

                foreach (var rec in recordings.EnumerateArray())
                {
                    var mbRecordingId = rec.GetProperty("id").GetString();
                    if (!string.IsNullOrEmpty(mbRecordingId))
                    {
                        matches.Add(new AcoustIdMatch(mbRecordingId, score));
                    }
                }
            }

            return matches.OrderByDescending(m => m.Score).ToList();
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
}

/// <summary>
/// A MusicBrainz recording ID returned by AcoustID with its match confidence score.
/// </summary>
public record AcoustIdMatch(string MbRecordingId, double Score);
