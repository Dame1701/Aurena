// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Concurrency;
using Aurena.Core.MessageBus;
using Aurena.Core.Remote;
using Aurena.Core.Subsonic;
using Aurena.Infrastructure.Data;
using Aurena.Playlists.AudioMuse;
using Aurena.Playlists.Editor;
using Aurena.Playlists.Models;
using Aurena.Playlists.Remote;
using Aurena.Playlists.Repository;
using Aurena.Playlists.Services;
using Aurena.Playlists.SmartPlaylists;
using Aurena.Playlists.Subsonic;
using Aurena.Playlists.TrackList;
using Aurena.UI;
using Aurena.UI.Editors;
using Aurena.UI.Extensions;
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
            .AddSingleton<BuiltInSmartPlaylists>()
            .AddTransient<SmartPlaylistEditorViewModel>()
            .AddSingleton<Func<SmartPlaylistEditorViewModel>>(sp =>
                sp.GetRequiredService<SmartPlaylistEditorViewModel>)
            .AddSingleton<ISmartPlaylistEditorLauncher, SmartPlaylistEditorLauncher>()
            // Per-item view model: needs services (bus + refresher) plus the runtime Playlist, so it is
            // built through an injected factory rather than registered directly or new-ed up by parents.
            .AddTransient<Func<Playlist, PlaylistViewModel>>(sp =>
            {
                var bus = sp.GetRequiredService<IMemoryMessageBus>();
                var refresher = sp.GetRequiredService<ISmartPlaylistRefresher>();
                return playlist => new PlaylistViewModel(bus, refresher, playlist);
            })
            .AddDbContext<PlaylistContext>()
            .AddUnitOfWork<PlaylistContext>()
            .AddDatabaseMigrator<PlaylistContext>(PlaylistMigrationsHistory.RenameLegacyTableAsync)
            .AddScoped<PlaylistRepository>()
            .AddSingleton<PlaylistsViewModel>()
            .AddSingleton<MediaPluginViewModel>(sp => sp.GetRequiredService<PlaylistsViewModel>())
            .AddSingleton<PlaylistMediaLibrary>()
            .AddHostedService<PlaylistMediaLibrary>(sp => sp.GetRequiredService<PlaylistMediaLibrary>())
            .AddSingleton<ISmartPlaylistRefresher>(sp => sp.GetRequiredService<PlaylistMediaLibrary>())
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