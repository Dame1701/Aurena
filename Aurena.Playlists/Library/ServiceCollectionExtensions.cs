// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.MediaLibrary;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Playlists.Library;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddPlaylistSource(this IServiceCollection services)
    {
        return services.AddSingleton<IPlaylistSource, PlaylistSource>();
    }
}
