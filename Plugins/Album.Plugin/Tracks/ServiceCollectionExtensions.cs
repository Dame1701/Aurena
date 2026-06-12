// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core;
using Audora.Core.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Album.Plugin.Tracks;

internal static class ServiceCollectionExtensions
{
    public static void AddTrackServices(this IServiceCollection services)
    {
        services
            .AddSingleton<ITrackStore, AlbumTrackStore>()
            .AddSingleton<ITrackSource, AlbumTrackSource>()
            .AddSingleton<IAlbumReleaseMatcher, AlbumReleaseMatcher>()
            .AddSingleton<ITrackFingerprintCoordinator, TrackFingerprintCoordinator>()
            .AddSingleton<IAlbumSaveCoordinator, AlbumSaveCoordinator>()
            // The editor needs its host (the track list) at construction, so it's built through a
            // factory that supplies the host alongside its DI dependencies — avoids a ctor cycle.
            .AddSingleton<Func<IAlbumEditorHost, AlbumMetadataEditorViewModel>>(sp =>
                host => ActivatorUtilities.CreateInstance<AlbumMetadataEditorViewModel>(sp, host))
            .AddSingleton<TrackListViewModel>();
    }
}