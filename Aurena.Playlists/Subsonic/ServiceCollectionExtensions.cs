// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Subsonic;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Playlists.Subsonic;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddPlaylistSubsonic(this IServiceCollection services)
    {
        return services.AddSingleton<ISubsonicPlaylistService, SubsonicPlaylistService>();
    }
}
