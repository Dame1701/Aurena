// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Remote;
using Microsoft.Extensions.DependencyInjection;

namespace Playlists.Plugin.Remote;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddPlaylistRemote(this IServiceCollection services)
        => services.AddSingleton<IRemoteSearchProvider, PlaylistRemoteSearchProvider>();
}