// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Playlists.AudioMuse;
using Aurena.Playlists.Data;
using Aurena.Playlists.Editor;
using Aurena.Playlists.MainView;
using Aurena.Playlists.Remote;
using Aurena.Playlists.Services;
using Aurena.Playlists.Shared;
using Aurena.Playlists.SmartPlaylists;
using Aurena.Playlists.Library;
using Aurena.Playlists.TrackList;
using Aurena.UI.Extensions;
using Avalonia.Controls.Templates;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Playlists;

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