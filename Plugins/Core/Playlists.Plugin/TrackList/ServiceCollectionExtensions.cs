// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.Extensions.DependencyInjection;

namespace Playlists.Plugin.TrackList;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddPlaylistTrackList(this IServiceCollection services)
        => services.AddSingleton<PlaylistTrackListViewModel>();
}