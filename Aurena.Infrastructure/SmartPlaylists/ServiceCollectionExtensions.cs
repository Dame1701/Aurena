// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.SmartPlaylists;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Infrastructure.SmartPlaylists;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddSmartPlaylists(this IServiceCollection services)
    {
        return services
            .AddSingleton<ITrackPropertyCatalog, TrackPropertyCatalog>()
            .AddSingleton<SmartPlaylistValidator>()
            .AddSingleton<QueryTranslator>()
            .AddSingleton<ITrackIndex, TrackIndexService>()
            .AddSingleton<ISmartPlaylistEngine, SmartPlaylistEngine>()
            .AddSingleton<IPlayHistoryService, PlayHistoryService>()
            .AddSingleton<PlaybackHistoryRecorder>()
            .AddHostedService(sp => sp.GetRequiredService<PlaybackHistoryRecorder>());
    }
}
