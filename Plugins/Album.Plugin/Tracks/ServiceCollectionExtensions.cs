// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core;
using Audora.Core.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Album.Plugin.Tracks;

public static class ServiceCollectionExtensions
{
    public static void AddTrackServices(this IServiceCollection services)
    {
        services
            .AddSingleton<ITrackStore, AlbumTrackStore>()
            .AddSingleton<ITrackSource, AlbumTrackSource>()
            .AddSingleton<IAlbumReleaseMatcher, AlbumReleaseMatcher>()
            .AddSingleton<ITrackFingerprintCoordinator, TrackFingerprintCoordinator>()
            .AddSingleton<IAlbumSaveCoordinator, AlbumSaveCoordinator>()
            .AddSingleton<TrackListViewModel>();
    }
}