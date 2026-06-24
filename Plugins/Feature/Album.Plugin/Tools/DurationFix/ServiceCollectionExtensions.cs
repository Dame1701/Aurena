// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Tracks;
using Microsoft.Extensions.DependencyInjection;

namespace Album.Plugin.Tools.DurationFix;

internal static class ServiceCollectionExtensions
{
    public static void AddDurationFixServices(this IServiceCollection services)
    {
        services
            .AddSingleton<IDurationFixService, DurationFixService>()
            .AddSingleton<FixDurationsAction>()
            .AddSingleton<IAlbumContextAction>(sp => sp.GetRequiredService<FixDurationsAction>());
    }
}