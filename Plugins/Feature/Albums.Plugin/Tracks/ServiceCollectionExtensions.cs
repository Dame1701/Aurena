// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Reconciliation;
using Aurena.UI;
using Microsoft.Extensions.DependencyInjection;

namespace Albums.Plugin.Tracks;

internal static class ServiceCollectionExtensions
{
    public static void AddTrackServices(this IServiceCollection services)
    {
        services
            // In-plugin consumers (TrackListViewModel, AlbumArtworkCacheService) depend on the concrete
            // AlbumTrackStore so they always get *this* store. The polymorphic ITrackStore (resolved as a
            // set by cross-plugin aggregators like Jukebox) routes through the same singleton — never as a
            // standalone registration, or a single-instance consumer would get whichever plugin registered
            // last (filesystem-ordered plugin discovery), which silently broke album hydration on Windows.
            .AddSingleton<AlbumTrackStore>()
            .AddSingleton<ITrackStore>(sp => sp.GetRequiredService<AlbumTrackStore>())
            .AddSingleton<ITrackSource, AlbumTrackSource>()
            // "Open source" on any track row outside its album (playlist/queue/search) → jumps to the album.
            .AddSingleton<ITrackContextAction, OpenTrackSourceAction>()
            // Pushes album tracks into the smart-playlist facet index as albums change.
            .AddHostedService<AlbumTrackIndexer>()
            // Retries indexing an album after a failed push/reconcile batch (durable queue).
            .AddSingleton<IReconciliationHandler, AlbumIndexReconciliationHandler>()
            .AddSingleton<IAlbumReleaseMatcher, AlbumReleaseMatcher>()
            .AddSingleton<ITrackFingerprintCoordinator, TrackFingerprintCoordinator>()
            .AddSingleton<IAlbumSaveCoordinator, AlbumSaveCoordinator>()
            .AddSingleton<IAudioFileProbe, AudioFileProbe>()
            .AddSingleton<IEditorDialogs, EditorDialogs>()
            .AddSingleton<EditorStateLoader>()
            // The commands hold no editor state (they take an EditorContext per call), so they are plain
            // singletons.
            .AddSingleton<AlbumSaveCommand>()
            .AddSingleton<WriteTagsCommand>()
            .AddSingleton<SyncFilenamesCommand>()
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