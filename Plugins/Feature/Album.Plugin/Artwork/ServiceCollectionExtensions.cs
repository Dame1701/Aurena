// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Extensibility;
using Aurena.UI;
using Microsoft.Extensions.DependencyInjection;

namespace Album.Plugin.Artwork;

internal static class ServiceCollectionExtensions
{
    public static void AddArtworkServices(this IServiceCollection services)
    {
        services
            .AddSingleton<IArtworkService, ArtworkService>()
            .AddSingleton<IAlbumArtworkCacheService, AlbumArtworkCacheService>()
            // Appends the library-wide artwork sweep to the end of the scan workflow (§12.4), so the host's
            // Scan tab never names artwork. No contributor → no post-scan sweep, scan still correct.
            .AddSingleton<IPostScanContributor, ArtworkPostScanContributor>();
    }
}