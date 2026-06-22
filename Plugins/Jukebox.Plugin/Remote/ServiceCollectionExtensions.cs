// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Remote;
using Microsoft.Extensions.DependencyInjection;

namespace Jukebox.Plugin.Remote;

internal static class ServiceCollectionExtensions
{
    public static void AddRemoteServices(this IServiceCollection services)
    {
        services.AddSingleton<IRemoteApiPlugin, JukeboxRemotePlugin>();
    }
}
