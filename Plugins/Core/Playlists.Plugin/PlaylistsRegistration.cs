// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Extensions;
using Avalonia.Controls.Templates;
using Microsoft.Extensions.DependencyInjection;
using Playlists.Plugin.AudioMuse;
using Playlists.Plugin.Data;
using Playlists.Plugin.Editor;
using Playlists.Plugin.Import;
using Playlists.Plugin.Library;
using Playlists.Plugin.MainView;
using Playlists.Plugin.Remote;
using Playlists.Plugin.Services;
using Playlists.Plugin.Shared;
using Playlists.Plugin.SmartPlaylists;
using Playlists.Plugin.TrackList;
using PlaylistsView = Playlists.Plugin.MainView.PlaylistsView;

namespace Playlists.Plugin;

internal static class PlaylistsRegistration
{
    internal static IServiceCollection AddPlaylists(this IServiceCollection services)
        => services
            .AddPlaylistData()
            .AddPlaylistLibrary()
            .AddPlaylistMainView()
            .AddPlaylistEditor()
            .AddPlaylistTrackList()
            .AddSmartPlaylists()
            .AddPlaylistShared()
            .AddAudioMuse()
            .AddPlaylistSource()
            .AddPlaylistImport()
            .AddPlaylistRemote();

    internal static DataTemplates RegisterPlaylistTemplates(this DataTemplates dataTemplates)
    {
        // PlaylistsView is qualified: MainView and Editor each declare a PlaylistsView.
        dataTemplates
            .RegisterTemplate(typeof(PlaylistsViewModel), typeof(PlaylistsView))
            .RegisterTemplate(typeof(PlaylistsEditorViewModel), typeof(PlaylistsEditorView))
            .RegisterTemplate(typeof(PlaylistTrackListViewModel), typeof(PlaylistTrackListView));

        return dataTemplates;
    }
}