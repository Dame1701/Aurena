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

// Finds a release by name on MusicBrainz, then asks the Cover Art Archive for that release's front cover.
internal sealed class MusicBrainzCoverArtSource(
    HttpClient httpClient,
    IRateLimiterRegistry rateLimiters,
    CoverArtArchiveClient archive,
    ILogger<MusicBrainzCoverArtSource> logger) : NameSearchCoverArtSource
{
    protected override async Task<byte[]?> FindAsync(
        string albumName, string artist, CancellationToken cancellationToken)
    {
        try
        {
            albumName = albumName.SanatiseName();
            artist = artist.SanatiseName();

            // Shares the "musicbrainz" limiter with the metadata client, so all callers respect the
            // single 1 req/sec budget MusicBrainz enforces per IP.
            var response = await rateLimiters.Get(WellKnownRateLimits.MusicBrainz.Key)
                .ExecuteAsync(ct => httpClient.GetAsync(ArtworkUrls.GetMusicBrainzUrl(albumName, artist, 5), ct),
                    cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("MusicBrainz returned {Status} for album '{Album}'", response.StatusCode,
                    albumName);
                return null;
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            var releases = JsonSerializer.Deserialize(json, CoverArtJsonContext.Default.MusicBrainzSearchResponseDto)
                ?.Releases ?? [];
            var release = releases.FirstOrDefault(r => r.ArtistCredit.Any(ac => CoverArtNames.Match(ac.Artist?.Name, artist)))
                          ?? (releases.Count == 1 ? releases[0] : null);

            return release is null ? null : await archive.GetReleaseFrontAsync(release.Id, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "MusicBrainz artwork fetch failed for album '{Album}'", albumName);
            return null;
        }
    }
}
