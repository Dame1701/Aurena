// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Remote;
using Audora.Core.Subsonic;
using Audora.Infrastructure.Data;
using Audora.Playlists.AudioMuse;
using Audora.Playlists.Editor;
using Audora.Playlists.Remote;
using Audora.Playlists.Repository;
using Audora.Playlists.Services;
using Audora.Playlists.Subsonic;
using Audora.Playlists.TrackList;
using Audora.UI;
using Audora.UI.Editors;
using Audora.UI.Extensions;
using Avalonia.Controls.Templates;
using Microsoft.Extensions.DependencyInjection;

namespace Audora.Playlists;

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