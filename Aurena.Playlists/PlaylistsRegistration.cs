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
using System.Reactive.Concurrency;
using Avalonia.Controls.Templates;
using Microsoft.Extensions.DependencyInjection;
using ReactiveUI.Avalonia;

namespace Aurena.Playlists;

public static class PlaylistsRegistration
{
    public static IServiceCollection AddPlaylists(this IServiceCollection services)
    {
        services
            // The UI scheduler the editor's track-load pipeline marshals onto. Registered explicitly so
            // the editor takes it as a required dependency rather than reaching for a static singleton.
            .AddSingleton<IScheduler>(AvaloniaScheduler.Instance)
            .AddSingleton<AudioMuseClient>()
            .AddSingleton<SmartPlaylists.BuiltInSmartPlaylists>()
            .AddTransient<SmartPlaylists.SmartPlaylistEditorViewModel>()
            .AddSingleton<Func<SmartPlaylists.SmartPlaylistEditorViewModel>>(sp =>
                sp.GetRequiredService<SmartPlaylists.SmartPlaylistEditorViewModel>)
            .AddSingleton<SmartPlaylists.ISmartPlaylistEditorLauncher, SmartPlaylists.SmartPlaylistEditorLauncher>()
            .AddDbContext<PlaylistContext>()
            .AddUnitOfWork<PlaylistContext>()
            .AddScoped<PlaylistRepository>()
            .AddSingleton<PlaylistsViewModel>()
            .AddSingleton<MediaPluginViewModel>(sp => sp.GetRequiredService<PlaylistsViewModel>())
            .AddSingleton<PlaylistMediaLibrary>()
            .AddHostedService<PlaylistMediaLibrary>(sp => sp.GetRequiredService<PlaylistMediaLibrary>())
            .AddSingleton<Services.ISmartPlaylistRefresher>(sp => sp.GetRequiredService<PlaylistMediaLibrary>())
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
            .RegisterTemplate(typeof(PlaylistsViewModel), typeof(PlaylistsView))
            .RegisterTemplate(typeof(PlaylistsEditorViewModel), typeof(PlaylistsEditorView))
            .RegisterTemplate(typeof(PlaylistTrackListViewModel), typeof(PlaylistTrackListView));

        return dataTemplates;
    }
}