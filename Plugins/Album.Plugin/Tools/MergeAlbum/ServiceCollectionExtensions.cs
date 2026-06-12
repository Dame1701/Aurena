// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Tracks;
using Microsoft.Extensions.DependencyInjection;

namespace Album.Plugin.Tools.MergeAlbum;

internal static class ServiceCollectionExtensions
{
    public static void AddMergeAlbumServices(this IServiceCollection services)
    {
        services
            .AddSingleton<IMergeAlbumService, MergeAlbumService>()
            .AddSingleton<MergeAlbumAction>()
            .AddSingleton<IAlbumContextAction>(sp => sp.GetRequiredService<MergeAlbumAction>());
    }
}