// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Remote;
using Album.Plugin.Repository;
using Album.Plugin.Search;
using Album.Plugin.Services;
using Album.Plugin.Subsonic;
using Album.Plugin.TrackList;
using Audora.Core;
using Audora.Core.MessageBus;
using Audora.Core.Remote;
using Audora.Services.Subsonic;
using Audora.UI;
using Audora.UI.Extensions;
using Avalonia.Controls.Templates;
using JetBrains.Annotations;
using Microsoft.Extensions.DependencyInjection;
using ISearchResultsViewModel = Audora.UI.ISearchResultsViewModel;

namespace Album.Plugin;

[UsedImplicitly]
public class RegisterPlugin : IPluginRegistration
{
    public void RegisterServices(ServiceCollection services)
    {
        services
            .AddDbContext<AlbumContext>()
            .AddScoped<AlbumRepository>()
            .AddTransient<Func<Models.Album, AlbumGridItemViewModel>>(sp =>
            {
                var artworkCache = sp.GetRequiredService<IAlbumArtworkCacheService>();
                var scopeFactory = sp.GetRequiredService<IServiceScopeFactory>();
                var bus = sp.GetRequiredService<IMemoryMessageBus>();
                var contextActions = sp.GetRequiredService<IEnumerable<IAlbumContextAction>>();
                return album => new AlbumGridItemViewModel(artworkCache, scopeFactory, bus, contextActions, album);
            })
            .AddSingleton<AlbumsPluginViewModel>()
            .AddSingleton<MediaPluginViewModel>(sp => sp.GetRequiredService<AlbumsPluginViewModel>())
            .AddSingleton<ITrackStore, AlbumTrackStore>()
            .AddSingleton<IArtworkService, ArtworkService>()
            .AddSingleton<AlbumScanner>()
            .AddSingleton<AlbumTagWriter>()
            .AddSingleton<AlbumMediaLibrary>()
            .AddHostedService<AlbumMediaLibrary>(sp => sp.GetRequiredService<AlbumMediaLibrary>())
            .AddSingleton<IAlbumArtworkCacheService, AlbumArtworkCacheService>()
            .AddSingleton<ISearchService, SearchService>()
            .AddSingleton<IMediaPoolService, MediaPoolService>()
            .AddSingleton<TrackListViewModel>()
            .AddSingleton<SearchResultsViewModel>()
            .AddSingleton<ISearchResultsViewModel>(sp => sp.GetRequiredService<SearchResultsViewModel>())
            .AddSingleton<ISubsonicLibraryService, SubsonicAlbumService>()
            .AddSingleton<AlbumRemoteSearchProvider>()
            .AddSingleton<IRemoteSearchProvider>(sp => sp.GetRequiredService<AlbumRemoteSearchProvider>());
    }

    public void RegisterDataTemplates(DataTemplates globalDataTemplates)
    {
        globalDataTemplates.RegisterTemplate(typeof(AlbumsPluginViewModel), typeof(AlbumsPluginView));
        globalDataTemplates.RegisterTemplate(typeof(TrackListViewModel), typeof(TrackListView));
        globalDataTemplates.RegisterTemplate(typeof(SearchResultsViewModel), typeof(SearchResultsView));
    }
}