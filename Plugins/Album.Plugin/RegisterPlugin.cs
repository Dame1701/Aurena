// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Repository;
using Album.Plugin.Services;
using Audora.Core;
using Audora.UI;
using Audora.UI.Extensions;
using Avalonia.Controls.Templates;
using JetBrains.Annotations;
using Microsoft.Extensions.DependencyInjection;

namespace Album.Plugin;

[UsedImplicitly]
public class RegisterPlugin : IPluginRegistration
{
    public void RegisterServices(ServiceCollection services)
    {
        services
            .AddDbContext<AlbumContext>()
            .AddScoped<AlbumRepository>()
            .AddScoped<MediaPoolRepository>()
            .AddSingleton<AlbumsPluginViewModel>()
            .AddSingleton<MediaPluginViewModel>(sp => sp.GetRequiredService<AlbumsPluginViewModel>())
            .AddSingleton<ITrackStore>(sp => sp.GetRequiredService<AlbumsPluginViewModel>())
            .AddSingleton<IArtworkService, ArtworkService>()
            .AddSingleton<AlbumMediaLibrary>()
            .AddHostedService<AlbumMediaLibrary>(sp => sp.GetRequiredService<AlbumMediaLibrary>())
            .AddSingleton<IAlbumArtworkCacheService, AlbumArtworkCacheService>()
            .AddSingleton<ISearchService, SearchService>()
            .AddSingleton<IMediaPoolService, MediaPoolService>();
    }

    public void RegisterDataTemplates(DataTemplates globalDataTemplates)
    {
        globalDataTemplates.RegisterTemplate(typeof(AlbumsPluginViewModel), typeof(AlbumsPluginView));
    }
}