// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Reconciliation;
using Microsoft.Extensions.DependencyInjection;

namespace Album.Plugin.Tracks;

internal static class ServiceCollectionExtensions
{
    public static void AddTrackServices(this IServiceCollection services)
    {
        services
            .AddSingleton<ITrackStore, AlbumTrackStore>()
            .AddSingleton<ITrackSource, AlbumTrackSource>()
            // Pushes album tracks into the smart-playlist facet index as albums change.
            .AddHostedService<AlbumTrackIndexer>()
            // Retries indexing an album after a failed push/reconcile batch (durable queue).
            .AddSingleton<IReconciliationHandler, AlbumIndexReconciliationHandler>()
            .AddSingleton<IAlbumReleaseMatcher, AlbumReleaseMatcher>()
            .AddSingleton<ITrackFingerprintCoordinator, TrackFingerprintCoordinator>()
            .AddSingleton<IAlbumSaveCoordinator, AlbumSaveCoordinator>()
            // The editor needs its host (the track list) at construction, so it's built through a
            // factory that supplies the host alongside its DI dependencies — avoids a ctor cycle.
            .AddSingleton<Func<IAlbumEditorHost, AlbumMetadataEditorViewModel>>(sp =>
                host => ActivatorUtilities.CreateInstance<AlbumMetadataEditorViewModel>(sp, host))
            // The fingerprint child shares the editor's host and edit session, so it too is built through
            // a factory that supplies those alongside its DI dependencies.
            .AddSingleton<Func<IAlbumEditorHost, TrackEditSession, TrackFingerprintViewModel>>(sp =>
                (host, session) =>
                    ActivatorUtilities.CreateInstance<TrackFingerprintViewModel>(sp, host, session))
            .AddSingleton<TrackListViewModel>();
    }
}