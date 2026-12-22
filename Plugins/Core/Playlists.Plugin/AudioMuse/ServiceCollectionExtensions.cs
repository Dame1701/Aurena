// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.Extensions.DependencyInjection;

namespace Playlists.Plugin.AudioMuse;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddAudioMuse(this IServiceCollection services)
        => services.AddSingleton<AudioMuseClient>();
}