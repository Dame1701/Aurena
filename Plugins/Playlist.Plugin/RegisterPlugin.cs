// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Services.Subsonic;
using Audora.UI;
using Audora.UI.Editors;
using Audora.UI.Extensions;
using Avalonia.Controls.Templates;
using JetBrains.Annotations;
using Microsoft.Extensions.DependencyInjection;
using Audora.Core.Remote;
using Playlist.Plugin.AudioMuse;
using Playlist.Plugin.Editor;
using Playlist.Plugin.Remote;
using Playlist.Plugin.Repository;
using Playlist.Plugin.Services;
using Playlist.Plugin.Subsonic;
using Playlist.Plugin.TrackList;

namespace Playlist.Plugin;

[UsedImplicitly]
public class RegisterPlugin : IPluginRegistration
{
    public void RegisterServices(ServiceCollection services)
    {
        services
            .AddSingleton<AudioMuseClient>()
            .AddDbContext<PlaylistContext>()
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
    }

    public void RegisterDataTemplates(DataTemplates globalDataTemplates)
    {
        globalDataTemplates
            .RegisterTemplate(typeof(PlaylistsPluginViewModel), typeof(PlaylistsPluginView))
            .RegisterTemplate(typeof(PlaylistsEditorViewModel), typeof(PlaylistsEditorView))
            .RegisterTemplate(typeof(PlaylistTrackListViewModel), typeof(PlaylistTrackListView));
    }
}