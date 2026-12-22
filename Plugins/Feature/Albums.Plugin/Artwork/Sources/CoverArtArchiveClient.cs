// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Services.RateLimiting;
using Microsoft.Extensions.Logging;

namespace Albums.Plugin.Artwork.Sources;

// The Cover Art Archive's front-cover images, behind its rate limit. Shared by the source that knows a release
// or release-group id up front and the MusicBrainz source that finds a release id by searching.
internal sealed class CoverArtArchiveClient(
    HttpClient httpClient, IRateLimiterRegistry rateLimiters, ILogger<CoverArtArchiveClient> logger)
{
    public Task<byte[]?> GetReleaseFrontAsync(string mbReleaseId, CancellationToken cancellationToken)
        => GetAsync(ArtworkUrls.GetCoverArtArchiveUrl(mbReleaseId), "release", mbReleaseId, cancellationToken);

    public Task<byte[]?> GetReleaseGroupFrontAsync(string mbReleaseGroupId, CancellationToken cancellationToken)
        => GetAsync(ArtworkUrls.GetCoverArtArchiveByReleaseGroupUrl(mbReleaseGroupId), "release-group",
            mbReleaseGroupId, cancellationToken);

    private async Task<byte[]?> GetAsync(string url, string kind, string id, CancellationToken cancellationToken)
    {
        try
        {
            return await rateLimiters.Get(WellKnownRateLimits.CoverArtArchive.Key)
                .ExecuteAsync(ct => httpClient.GetByteArrayAsync(url, ct), cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogDebug(ex, "CAA {Kind} fetch failed for '{Id}'", kind, id);
            return null;
        }
    }
}
