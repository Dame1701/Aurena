// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Artwork.Sources;
using Aurena.Core.Services.RateLimiting;
using Aurena.Extensibility;
using Aurena.UI;
using Microsoft.Extensions.DependencyInjection;

namespace Albums.Plugin.Artwork;

internal static class ServiceCollectionExtensions
{
    public static void AddArtworkServices(this IServiceCollection services)
    {
        // Per-host request pacing for the vendors only artwork talks to (MusicBrainz is registered by the
        // metadata services, which share it).
        services.AddRateLimiter(WellKnownRateLimits.ITunes);
        services.AddRateLimiter(WellKnownRateLimits.Deezer);
        services.AddRateLimiter(WellKnownRateLimits.CoverArtArchive);

        // Registration order is the order art is looked for: the exact MusicBrainz ids first, then the name
        // searches, and the album's own folder only when no vendor has it.
        services.AddHttpClient<CoverArtArchiveClient>(IdentifyAsAurena);
        services
            .AddTransient<ICoverArtSource, CoverArtArchiveCoverArtSource>()
            .AddWebCoverArtSource<ITunesCoverArtSource>()
            .AddWebCoverArtSource<MusicBrainzCoverArtSource>()
            .AddWebCoverArtSource<DeezerCoverArtSource>()
            .AddTransient<ICoverArtSource, FolderCoverArtSource>()
            .AddTransient<IArtworkService, ArtworkService>();

        services
            .AddHostedService<AlbumArtworkRequestHandler>()
            .AddSingleton<IAlbumArtworkCacheService, AlbumArtworkCacheService>()
            // Appends the library-wide artwork sweep to the end of the scan workflow (§12.4), so the host's
            // Scan tab never names artwork. No contributor → no post-scan sweep, scan still correct.
            .AddSingleton<IPostScanContributor, ArtworkPostScanContributor>();
    }

    // Registers a source that searches a web service: its own HTTP client, then the source itself as an
    // ICoverArtSource in the order registered.
    private static IServiceCollection AddWebCoverArtSource<TSource>(this IServiceCollection services)
        where TSource : class, ICoverArtSource
    {
        services.AddHttpClient<TSource>(IdentifyAsAurena);
        return services.AddTransient<ICoverArtSource>(sp => sp.GetRequiredService<TSource>());
    }

    // The artwork vendors (iTunes, Deezer, MusicBrainz) ask API clients to identify themselves.
    private static void IdentifyAsAurena(HttpClient client)
        => client.DefaultRequestHeaders.UserAgent.ParseAdd("Aurena/1.0");
}
