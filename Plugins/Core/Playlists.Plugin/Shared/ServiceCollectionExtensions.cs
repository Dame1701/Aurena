// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.UI;
using Microsoft.Extensions.DependencyInjection;
using Playlists.Plugin.Data.Models;
using Playlists.Plugin.Library;
using Playlists.Plugin.Services;

namespace Playlists.Plugin.Shared;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddPlaylistShared(this IServiceCollection services)
    {
        // Per-item view model: needs services (bus + refresher) plus the runtime playlist snapshot, so it is
        // built through an injected factory rather than registered directly or new-ed up by parents. Typed
        // on the public TrackCollectionSnapshot base (the internal PlaylistSnapshot flows through it) so the
        // factory dependency stays expressible in the public parent view-model constructors.
        return services.AddTransient<Func<TrackCollectionSnapshot, PlaylistViewModel>>(sp =>
        {
            var bus = sp.GetRequiredService<IMemoryMessageBus>();
            var refresher = sp.GetRequiredService<ISmartPlaylistRefresher>();

            // Whatever plugins contribute to a collection menu (AudioTransformation's "Export…"), plus the
            // resolver that turns this playlist's path-less rows into real tracks when such an action runs.
            var collectionActions = sp.GetServices<ICollectionContextAction>().ToList();
            var resolver = sp.GetRequiredService<IPlaylistTrackResolver>();

            return playlist => new PlaylistViewModel(
                bus, refresher, playlist, collectionActions,
                snapshot => resolver.ResolveAsync(((PlaylistSnapshot)snapshot).Rows));
        });
    }
}