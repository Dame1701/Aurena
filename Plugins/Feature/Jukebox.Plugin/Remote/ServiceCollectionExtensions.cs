// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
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