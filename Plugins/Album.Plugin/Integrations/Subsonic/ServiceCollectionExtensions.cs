// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Subsonic;
using Microsoft.Extensions.DependencyInjection;

namespace Album.Plugin.Integrations.Subsonic;

internal static class ServiceCollectionExtensions
{
    public static void AddSubsonicIntegration(this IServiceCollection services)
    {
        services.AddSingleton<ISubsonicLibraryService, SubsonicAlbumService>();
    }
}