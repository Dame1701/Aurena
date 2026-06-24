// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.SmartPlaylists;
using Microsoft.Extensions.DependencyInjection;

namespace Playlists.Plugin.SmartPlaylists;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddSmartPlaylists(this IServiceCollection services)
    {
        return services
            // The query/index engine — moved here from the host when the facet read model joined
            // PlaylistContext. Singletons over scoped contexts, like the kernel rating/play services.
            .AddSingleton<ITrackPropertyCatalog, TrackPropertyCatalog>()
            .AddSingleton<SmartPlaylistValidator>()
            .AddSingleton<QueryTranslator>()
            .AddSingleton<ITrackIndex, TrackIndexService>()
            .AddSingleton<ISmartPlaylistEngine, SmartPlaylistEngine>()
            .AddSingleton<IPlayHistoryService, PlayHistoryService>()
            .AddSingleton<PlaybackHistoryRecorder>()
            .AddHostedService(sp => sp.GetRequiredService<PlaybackHistoryRecorder>())
            // Keeps the index's Rating facet in step with the kernel rating store.
            .AddHostedService<RatingFacetSync>()
            // The editor UI.
            .AddSingleton<BuiltInSmartPlaylists>()
            .AddTransient<SmartPlaylistEditorViewModel>()
            .AddSingleton<Func<SmartPlaylistEditorViewModel>>(sp =>
                sp.GetRequiredService<SmartPlaylistEditorViewModel>)
            .AddSingleton<ISmartPlaylistEditorLauncher, SmartPlaylistEditorLauncher>();
    }
}
