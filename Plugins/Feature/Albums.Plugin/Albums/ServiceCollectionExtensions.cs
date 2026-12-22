// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Tracks;
using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.Core.Services;
using Aurena.Extensibility;
using Aurena.UI;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Albums;

internal static class ServiceCollectionExtensions
{
    public static void AddAlbumServices(this IServiceCollection services)
    {
        services
            .AddSingleton<IPendingFolderDeletes>(sp => new PendingFolderDeletes(
                Path.Combine(AurenaPaths.DataDirectory, "pending_deletes.json"),
                sp.GetRequiredService<ILogger<PendingFolderDeletes>>()))
            .AddSingleton<IAlbumFolderSyncService, AlbumFolderSyncService>()
            // The album relocation workflow (§12.2): its file-set descriptor for the engine's copy node. The
            // domain nodes it uses (pointer-flip, cleanup) are discovered by the engine at boot by reflection.
            .AddSingleton<IFileCollectionDescriptorProvider, AlbumRelocateDescriptorProvider>()
            // How a producing workflow (CD rip, import) obtains the nodes that record an album, without
            // referencing this plugin — §17.3. No contributor → nowhere to put a ripped album → no rip.
            .AddSingleton<IAlbumIngestionContributor, AlbumIngestionContributor>()
            // The Albums tab's step in the first-run tour; absent if this plugin is.
            .AddSingleton<IOnboardingStep, AlbumsOnboardingStep>()
            // Reports this slice's track count for a pool so the pool-delete confirmation can total it.
            .AddSingleton<IPoolContentContributor, AlbumPoolContentContributor>()
            .AddTransient<Func<Models.AlbumSnapshot, AlbumGridItemViewModel>>(sp =>
            {
                var artworkCache = sp.GetRequiredService<IAlbumArtworkCacheService>();
                var mediaPoolService = sp.GetRequiredService<IMediaPoolService>();
                var bus = sp.GetRequiredService<IMemoryMessageBus>();
                var contextActions = sp.GetRequiredService<IEnumerable<IAlbumContextAction>>();
                var collectionActions = sp.GetRequiredService<IEnumerable<ICollectionContextAction>>();
                var scopeFactory = sp.GetRequiredService<IServiceScopeFactory>();
                var workflowEngine = sp.GetRequiredService<IWorkflowEngine>();
                var folderContentRemover = sp.GetRequiredService<IFolderContentRemover>();
                return album => new AlbumGridItemViewModel(
                    artworkCache, mediaPoolService, bus, contextActions, collectionActions,
                    scopeFactory, workflowEngine, folderContentRemover, album);
            })
            // The relocation behind a rename: planned from the editor's save, run as a durable workflow.
            .AddSingleton<AlbumRelocationPlanner>()
            .AddSingleton<IAlbumRelocationSubmitter, AlbumRelocationSubmitter>()
            .AddSingleton<AlbumsPluginViewModel>()
            .AddSingleton<MediaPluginViewModel>(sp => sp.GetRequiredService<AlbumsPluginViewModel>())
            .AddSingleton<AlbumCache>()
            .AddSingleton<IAlbumEditStore, AlbumEditStore>()
            .AddSingleton<AlbumCommandHandler>()
            .AddSingleton<AlbumSearchIndexBuilder>()
            .AddSingleton<AlbumLibraryQueryService>()
            .AddSingleton<AlbumScanSessionFactory>()
            .AddSingleton<AlbumMediaLibrary>()
            .AddHostedService<AlbumMediaLibrary>(sp => sp.GetRequiredService<AlbumMediaLibrary>())
            .AddSingleton<ISearchIndexRebuilder>(sp => sp.GetRequiredService<AlbumMediaLibrary>())
            .AddSingleton<IMediaScanConsumer>(sp => sp.GetRequiredService<AlbumMediaLibrary>());
    }
}