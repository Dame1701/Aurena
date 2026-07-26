// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Reconciliation;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Album.Plugin.Tracks;

internal static class ServiceCollectionExtensions
{
    public static void AddTrackServices(this IServiceCollection services)
    {
        services
            // Contributes the write-tags node to the engine's registry at boot (§7, §12.1).
            .AddSingleton<IWorkflowNodeRegistration, WriteTagsNodeRegistration>()
            // In-plugin consumers (TrackListViewModel, AlbumArtworkCacheService) depend on the concrete
            // AlbumTrackStore so they always get *this* store. The polymorphic ITrackStore (resolved as a
            // set by cross-plugin aggregators like Jukebox) routes through the same singleton — never as a
            // standalone registration, or a single-instance consumer would get whichever plugin registered
            // last (filesystem-ordered plugin discovery), which silently broke album hydration on Windows.
            .AddSingleton<AlbumTrackStore>()
            .AddSingleton<ITrackStore>(sp => sp.GetRequiredService<AlbumTrackStore>())
            .AddSingleton<ITrackSource, AlbumTrackSource>()
            // Pushes album tracks into the smart-playlist facet index as albums change.
            .AddHostedService<AlbumTrackIndexer>()
            // Retries indexing an album after a failed push/reconcile batch (durable queue).
            .AddSingleton<IReconciliationHandler, AlbumIndexReconciliationHandler>()
            .AddSingleton<IAlbumReleaseMatcher, AlbumReleaseMatcher>()
            .AddSingleton<ITrackFingerprintCoordinator, TrackFingerprintCoordinator>()
            .AddSingleton<IAlbumSaveCoordinator, AlbumSaveCoordinator>()
            .AddSingleton<IEditorDialogs, EditorDialogs>()
            .AddSingleton<EditorStateLoader>()
            // The save workflow shares the editor's host, edit session and Conflict gate, so it is built
            // through a factory that supplies those alongside its DI dependencies.
            .AddSingleton<Func<IAlbumEditorHost, TrackEditSession, AlbumSaveConflictGate, AlbumSaveWorkflow>>(sp =>
                (host, session, conflict) =>
                    ActivatorUtilities.CreateInstance<AlbumSaveWorkflow>(sp, host, session, conflict))
            .AddSingleton<Func<IAlbumEditorHost, AlbumSaveConflictGate, WriteTagsWorkflow>>(sp =>
                (host, conflict) =>
                    ActivatorUtilities.CreateInstance<WriteTagsWorkflow>(sp, host, conflict))
            .AddSingleton<Func<IAlbumEditorHost, TrackEditSession, SyncFilenamesWorkflow>>(sp =>
                (host, session) =>
                    ActivatorUtilities.CreateInstance<SyncFilenamesWorkflow>(sp, host, session))
            // The editor needs its host (the track list) at construction, so it's built through a
            // factory that supplies the host alongside its DI dependencies — avoids a ctor cycle.
            .AddSingleton<Func<IAlbumEditorHost, AlbumMetadataEditorViewModel>>(sp =>
                host => ActivatorUtilities.CreateInstance<AlbumMetadataEditorViewModel>(sp, host))
            // The fingerprint and persistence children share the editor's host and edit session, so they
            // too are built through factories that supply those alongside their DI dependencies.
            .AddSingleton<Func<IAlbumEditorHost, TrackEditSession, TrackFingerprintViewModel>>(sp =>
                (host, session) =>
                    ActivatorUtilities.CreateInstance<TrackFingerprintViewModel>(sp, host, session))
            .AddSingleton<Func<IAlbumEditorHost, TrackEditSession, AlbumPersistenceViewModel>>(sp =>
                (host, session) =>
                    ActivatorUtilities.CreateInstance<AlbumPersistenceViewModel>(sp, host, session))
            .AddSingleton<TrackListViewModel>();
    }
}