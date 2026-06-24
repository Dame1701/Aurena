// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Playlists.Plugin.AudioMuse;
using Playlists.Plugin.Data;
using Playlists.Plugin.Editor;
using Playlists.Plugin.MainView;
using Playlists.Plugin.Remote;
using Playlists.Plugin.Services;
using Playlists.Plugin.Shared;
using Playlists.Plugin.SmartPlaylists;
using Playlists.Plugin.Library;
using Playlists.Plugin.TrackList;
using Aurena.UI.Extensions;
using Avalonia.Controls.Templates;
using Microsoft.Extensions.DependencyInjection;

namespace Playlists.Plugin;

internal static class PlaylistsRegistration
{
    internal static IServiceCollection AddPlaylists(this IServiceCollection services)
    {
        return services
            .AddPlaylistData()
            .AddPlaylistLibrary()
            .AddPlaylistMainView()
            .AddPlaylistEditor()
            .AddPlaylistTrackList()
            .AddSmartPlaylists()
            .AddPlaylistShared()
            .AddAudioMuse()
            .AddPlaylistSource()
            .AddPlaylistRemote();
    }

    internal static DataTemplates RegisterPlaylistTemplates(this DataTemplates dataTemplates)
    {
        // PlaylistsView is qualified: MainView and Editor each declare a PlaylistsView.
        dataTemplates
            .RegisterTemplate(typeof(MainView.PlaylistsViewModel), typeof(MainView.PlaylistsView))
            .RegisterTemplate(typeof(Editor.PlaylistsEditorViewModel), typeof(Editor.PlaylistsEditorView))
            .RegisterTemplate(typeof(TrackList.PlaylistTrackListViewModel), typeof(TrackList.PlaylistTrackListView));

        return dataTemplates;
    }
}