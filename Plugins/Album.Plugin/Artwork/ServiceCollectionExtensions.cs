// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.UI;
using Microsoft.Extensions.DependencyInjection;

namespace Album.Plugin.Artwork;

internal static class ServiceCollectionExtensions
{
    public static void AddArtworkServices(this IServiceCollection services)
    {
        services
            .AddSingleton<IArtworkService, ArtworkService>()
            .AddSingleton<IAlbumArtworkCacheService, AlbumArtworkCacheService>();
    }
}