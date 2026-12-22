// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Albums;
using Albums.Plugin.Tracks;
using Microsoft.Extensions.DependencyInjection;

namespace Albums.Plugin.Tools.MergeAlbum;

internal static class ServiceCollectionExtensions
{
    public static void AddMergeAlbumServices(this IServiceCollection services)
    {
        services
            .AddSingleton<IMergeAlbumService, MergeAlbumService>()
            .AddSingleton<MergePlanBuilder>()
            .AddSingleton<MergeAlbumAction>()
            .AddSingleton<IAlbumContextAction>(sp => sp.GetRequiredService<MergeAlbumAction>());
    }
}