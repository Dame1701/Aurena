// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Remote;
using Aurena.Core.Subsonic;
using Aurena.Infrastructure.Data;
using Aurena.Playlists.AudioMuse;
using Aurena.Playlists.Editor;
using Aurena.Playlists.Remote;
using Aurena.Playlists.Repository;
using Aurena.Playlists.Services;
using Aurena.Playlists.Subsonic;
using Aurena.Playlists.TrackList;
using Aurena.UI;
using Aurena.UI.Editors;
using Aurena.UI.Extensions;
using Avalonia.Controls.Templates;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Playlists;

public static class PlaylistsRegistration
{
    public static IServiceCollection AddPlaylists(this IServiceCollection services)
    {
        services
            .AddSingleton<AudioMuseClient>()
            .AddDbContext<PlaylistContext>()
            .AddUnitOfWork<PlaylistContext>()
            .AddScoped<PlaylistRepository>()
            .AddSingleton<PlaylistsPluginViewModel>()
            .AddSingleton<MediaPluginViewModel>(sp => sp.GetRequiredService<PlaylistsPluginViewModel>())
            .AddSingleton<PlaylistMediaLibrary>()
            .AddHostedService<PlaylistMediaLibrary>(sp => sp.GetRequiredService<PlaylistMediaLibrary>())
            .AddSingleton<PlaylistsEditorViewModel>()
            .AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<PlaylistsEditorViewModel>())
            .AddSingleton<PlaylistTrackListViewModel>()
            .AddSingleton<ISubsonicPlaylistService, SubsonicPlaylistService>()
            .AddSingleton<IRemoteSearchProvider, PlaylistRemoteSearchProvider>();

        return services;
    }

    public static DataTemplates RegisterPlaylistTemplates(this DataTemplates dataTemplates)
    {
        dataTemplates
            .RegisterTemplate(typeof(PlaylistsPluginViewModel), typeof(PlaylistsPluginView))
            .RegisterTemplate(typeof(PlaylistsEditorViewModel), typeof(PlaylistsEditorView))
            .RegisterTemplate(typeof(PlaylistTrackListViewModel), typeof(PlaylistTrackListView));

        return dataTemplates;
    }
}