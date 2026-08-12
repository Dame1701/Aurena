// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.UI.TrackList;

public static class ServiceCollectionExtensions
{
    // Registers the shared track-row context-action surface: the host's own "Play Next" / "Add to Queue"
    // gestures plus the builder every details track list injects to render whatever actions are contributed
    // (these two and any plugin's, e.g. Extract Tracks). Called once from the host composition root.
    public static IServiceCollection AddTrackContextActions(this IServiceCollection services)
    {
        services.AddSingleton<ITrackContextAction, PlayNextTrackAction>();
        services.AddSingleton<ITrackContextAction, AddToQueueTrackAction>();
        services.AddSingleton<TrackContextActions>();
        return services;
    }
}
