// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Albums;
using Album.Plugin.Artwork;
using Album.Plugin.Data.Repository;
using Album.Plugin.Integrations.Subsonic;
using Album.Plugin.MediaScan;
using Album.Plugin.Metadata;
using Album.Plugin.Search;
using Album.Plugin.Tools.DurationFix;
using Album.Plugin.Tracks;
using Audora.Core;
using Audora.Core.Abstractions;
using Audora.Core.MessageBus;
using Audora.Core.Remote;
using Audora.Services.Subsonic;
using Audora.UI;
using Audora.UI.Editors;
using Audora.UI.Extensions;
using Avalonia.Controls.Templates;
using JetBrains.Annotations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Models = Album.Plugin.Data.Models;
using ISearchResultsViewModel = Audora.UI.ISearchResultsViewModel;

namespace Album.Plugin;

[UsedImplicitly]
public class RegisterPlugin : IPluginRegistration
{
    public void RegisterServices(ServiceCollection services)
    {
        services.AddSingleton<AcoustIdSettings>(sp =>
        {
            var config = sp.GetRequiredService<IConfiguration>();
            return config.GetSection(AcoustIdSettings.SectionName).Get<AcoustIdSettings>() ?? new AcoustIdSettings();
        });

        services
            .AddDbContext<AlbumContext>()
            .AddScoped<IAlbumRepository, AlbumRepository>()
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
            .AddSingleton<ITrackSource, AlbumTrackSource>()
            .AddSingleton<IArtworkService, ArtworkService>()
            .AddSingleton<ITrackScanService, TrackScanService>()
            .AddSingleton<IAlbumAssemblyService, AlbumAssemblyService>()
            .AddSingleton<ISidecarService, SidecarService>()
            .AddSingleton<IFpcalcService, FpcalcService>()
            .AddSingleton<IAcoustIdClient, AcoustIdClient>()
            .AddSingleton<IMusicBrainzClient, MusicBrainzClient>()
            .AddSingleton<IMetadataManagementService, MetadataManagementService>()
            .AddSingleton<ITrackIdentificationService, TrackIdentificationService>()
            .AddSingleton<MediaScanViewModel>()
            .AddSingleton<IDurationFixService, DurationFixService>()
            .AddSingleton<FixDurationsAction>()
            .AddSingleton<IAlbumContextAction>(sp => sp.GetRequiredService<FixDurationsAction>())
            .AddSingleton<IAlbumTagWriter, AlbumTagWriter>()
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

        services.AddSingleton<MediaScanSettingsEditorViewModel>(sp =>
            new MediaScanSettingsEditorViewModel(
                sp.GetRequiredService<IMemoryMessageBus>(),
                sp.GetRequiredService<AcoustIdSettings>()));
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<MediaScanSettingsEditorViewModel>());

        services.AddHttpClient("AcoustID");
        services.AddHttpClient("MusicBrainz", client =>
        {
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Audora/1.0 ( https://github.com/AudoraMusic/Audora )");
        });
    }

    public void RegisterDataTemplates(DataTemplates globalDataTemplates)
    {
        globalDataTemplates.RegisterTemplate(typeof(AlbumsPluginViewModel), typeof(AlbumsPluginView));
        globalDataTemplates.RegisterTemplate(typeof(MediaScanViewModel), typeof(MediaScanView));
        globalDataTemplates.RegisterTemplate(typeof(MediaScanSettingsEditorViewModel),
            typeof(MediaScanSettingsEditorView));
        globalDataTemplates.RegisterTemplate(typeof(TrackListViewModel), typeof(TrackListView));
        globalDataTemplates.RegisterTemplate(typeof(SearchResultsViewModel), typeof(SearchResultsView));
    }
}