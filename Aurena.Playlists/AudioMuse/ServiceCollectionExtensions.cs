// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Playlists.AudioMuse;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddAudioMuse(this IServiceCollection services)
    {
        return services.AddSingleton<AudioMuseClient>();
    }
}
