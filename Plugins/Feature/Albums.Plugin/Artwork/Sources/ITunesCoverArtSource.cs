// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using Aurena.Core;
using Aurena.Core.Services.RateLimiting;
using Microsoft.Extensions.Logging;

namespace Albums.Plugin.Artwork.Sources;

internal sealed class ITunesCoverArtSource(
    HttpClient httpClient, IRateLimiterRegistry rateLimiters, ILogger<ITunesCoverArtSource> logger)
    : NameSearchCoverArtSource
{
    protected override async Task<byte[]?> FindAsync(
        string albumName, string artist, CancellationToken cancellationToken)
    {
        try
        {
            albumName = albumName.SanatiseName();
            var response = await rateLimiters.Get(WellKnownRateLimits.ITunes.Key)
                .ExecuteAsync(ct => httpClient.GetAsync(ArtworkUrls.GetItunesUrl(albumName, 10), ct),
                    cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("iTunes returned {Status} for album '{Album}'", response.StatusCode, albumName);
                return null;
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            var results = JsonSerializer.Deserialize(json, CoverArtJsonContext.Default.AppleITunesSearchResponseDto)
                ?.Results ?? [];
            var found = results.FirstOrDefault(a => CoverArtNames.Match(a.ArtistName, artist))
                        ?? (results.Count == 1 ? results[0] : null);

            return found is null || string.IsNullOrEmpty(found.ArtworkUrl600)
                ? null
                : await httpClient.GetByteArrayAsync(found.ArtworkUrl600, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "iTunes artwork fetch failed for album '{Album}'", albumName);
            return null;
        }
    }
}
