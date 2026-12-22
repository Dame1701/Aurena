// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Albums;
using Albums.Plugin.Tracks;
using Microsoft.Extensions.DependencyInjection;

namespace Albums.Plugin.Tools.DurationFix;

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