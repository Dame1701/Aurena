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

internal sealed class DeezerCoverArtSource(
    HttpClient httpClient, IRateLimiterRegistry rateLimiters, ILogger<DeezerCoverArtSource> logger)
    : NameSearchCoverArtSource
{
    protected override async Task<byte[]?> FindAsync(
        string albumName, string artist, CancellationToken cancellationToken)
    {
        try
        {
            albumName = albumName.SanatiseName();
            artist = artist.SanatiseName();

            var response = await rateLimiters.Get(WellKnownRateLimits.Deezer.Key)
                .ExecuteAsync(ct => httpClient.GetAsync(ArtworkUrls.GetDeezerUrl(albumName, artist, 10), ct),
                    cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Deezer returned {Status} for album '{Album}'", response.StatusCode, albumName);
                return null;
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            var data = JsonSerializer.Deserialize(json, CoverArtJsonContext.Default.DeezerSearchResponseDto)
                ?.Data ?? [];
            var found = data.FirstOrDefault(a => CoverArtNames.Match(a.Artist?.Name, artist))
                        ?? (data.Count == 1 ? data[0] : null);

            return found is null || string.IsNullOrEmpty(found.CoverXl)
                ? null
                : await httpClient.GetByteArrayAsync(found.CoverXl, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Deezer artwork fetch failed for album '{Album}'", albumName);
            return null;
        }
    }
}
