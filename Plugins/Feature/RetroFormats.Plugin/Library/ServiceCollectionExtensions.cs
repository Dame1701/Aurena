// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Services;
using Aurena.Extensibility;
using Aurena.UI;
using Microsoft.Extensions.DependencyInjection;

namespace RetroFormats.Plugin.Library;

internal static class ServiceCollectionExtensions
{
    public static void AddLibraryServices(this IServiceCollection services)
    {
        services.AddSingleton<ITrackSource, RetroTrackSource>();
        // The Retro tab's step in the first-run tour; absent if this plugin is.
        services.AddSingleton<IOnboardingStep, RetroOnboardingStep>();
        // Reports this slice's subsong count for a pool so the pool-delete confirmation can total it.
        services.AddSingleton<IPoolContentContributor, RetroPoolContentContributor>();
        services.AddSingleton<RetroCollectionLoader>();
        // Lets remote browse/play resolve a retro collection to its hydrated tracks.
        services.AddSingleton<ITrackStore, RetroTrackStore>();
        // "Open source" on any subsong row outside its collection (playlist/queue/search) → jumps to it.
        services.AddSingleton<ITrackContextAction, OpenTrackSourceAction>();

        services.AddSingleton<RetroTrackListViewModel>();
        services.AddSingleton<RetroLibraryPluginViewModel>();
        services.AddSingleton<MediaPluginViewModel>(
            sp => sp.GetRequiredService<RetroLibraryPluginViewModel>());

        services.AddSingleton<RetroMediaLibrary>();
        services.AddHostedService<RetroMediaLibrary>(sp => sp.GetRequiredService<RetroMediaLibrary>());
        services.AddSingleton<ISearchIndexRebuilder>(sp => sp.GetRequiredService<RetroMediaLibrary>());
        services.AddSingleton<IMediaScanConsumer>(sp => sp.GetRequiredService<RetroMediaLibrary>());
    }
}