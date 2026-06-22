// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.MessageBus;
using Aurena.Playlists.Data.Models;
using Aurena.Playlists.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Playlists.Shared;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddPlaylistShared(this IServiceCollection services)
    {
        // Per-item view model: needs services (bus + refresher) plus the runtime Playlist, so it is
        // built through an injected factory rather than registered directly or new-ed up by parents.
        return services.AddTransient<Func<Playlist, PlaylistViewModel>>(sp =>
        {
            var bus = sp.GetRequiredService<IMemoryMessageBus>();
            var refresher = sp.GetRequiredService<ISmartPlaylistRefresher>();
            return playlist => new PlaylistViewModel(bus, refresher, playlist);
        });
    }
}
