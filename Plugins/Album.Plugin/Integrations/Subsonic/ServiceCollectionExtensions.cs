// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Services.Subsonic;
using Microsoft.Extensions.DependencyInjection;

namespace Album.Plugin.Integrations.Subsonic;

public static class ServiceCollectionExtensions
{
    public static void AddSubsonicIntegration(this IServiceCollection services)
    {
        services.AddSingleton<ISubsonicLibraryService, SubsonicAlbumService>();
    }
}
