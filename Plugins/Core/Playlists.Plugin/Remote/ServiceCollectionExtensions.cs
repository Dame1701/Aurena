// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Remote;
using Microsoft.Extensions.DependencyInjection;

namespace Playlists.Plugin.Remote;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddPlaylistRemote(this IServiceCollection services)
    {
        return services.AddSingleton<IRemoteSearchProvider, PlaylistRemoteSearchProvider>();
    }
}
