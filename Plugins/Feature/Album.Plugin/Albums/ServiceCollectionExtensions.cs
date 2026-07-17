// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Tracks;
using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.Core.Services;
using Aurena.UI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Albums;

internal static class ServiceCollectionExtensions
{
    public static void AddAlbumServices(this IServiceCollection services)
    {
        services
            .AddSingleton<IPendingDeletesService>(sp => new PendingDeletesService(
                Path.Combine(AurenaPaths.DataDirectory, "pending_deletes.json"),
                sp.GetRequiredService<ILogger<PendingDeletesService>>()))
            .AddSingleton<IAlbumFolderSyncService, AlbumFolderSyncService>()
            .AddTransient<Func<Models.AlbumSnapshot, AlbumGridItemViewModel>>(sp =>
            {
                var artworkCache = sp.GetRequiredService<IAlbumArtworkCacheService>();
                var mediaPoolService = sp.GetRequiredService<IMediaPoolService>();
                var bus = sp.GetRequiredService<IMemoryMessageBus>();
                var contextActions = sp.GetRequiredService<IEnumerable<IAlbumContextAction>>();
                return album => new AlbumGridItemViewModel(artworkCache, mediaPoolService, bus, contextActions, album);
            })
            .AddSingleton<AlbumsPluginViewModel>()
            .AddSingleton<MediaPluginViewModel>(sp => sp.GetRequiredService<AlbumsPluginViewModel>())
            .AddSingleton<AlbumCache>()
            .AddSingleton<AlbumCommandHandler>()
            .AddSingleton<AlbumSearchIndexBuilder>()
            .AddSingleton<AlbumLibraryQueryService>()
            .AddSingleton<AlbumMediaLibrary>()
            .AddHostedService<AlbumMediaLibrary>(sp => sp.GetRequiredService<AlbumMediaLibrary>())
            .AddSingleton<ISearchIndexRebuilder>(sp => sp.GetRequiredService<AlbumMediaLibrary>())
            .AddSingleton<IMediaScanConsumer>(sp => sp.GetRequiredService<AlbumMediaLibrary>());
    }
}