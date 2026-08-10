// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Albums.Plugin.Tracks;
using Microsoft.Extensions.DependencyInjection;

namespace Albums.Plugin.Tools.MergeAlbum;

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