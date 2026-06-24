// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Playlists.TrackList;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddPlaylistTrackList(this IServiceCollection services)
    {
        return services.AddSingleton<PlaylistTrackListViewModel>();
    }
}
