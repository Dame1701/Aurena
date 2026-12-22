// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.UI.TrackList;

public static class ServiceCollectionExtensions
{
    // Registers the shared track-row context-action surface: the host's own "Play Next" / "Add to Queue" /
    // "Locate file in file system" gestures plus the builder every details track list injects to render whatever
    // actions are contributed (these plus any plugin's, e.g. Extract Tracks). Called once from the host root.
    public static IServiceCollection AddTrackContextActions(this IServiceCollection services)
    {
        services.AddSingleton<ITrackContextAction, PlayNextTrackAction>();
        services.AddSingleton<ITrackContextAction, AddToQueueTrackAction>();
        services.AddSingleton<ITrackContextAction, RevealTrackFileAction>();
        services.AddSingleton<TrackContextActions>();
        return services;
    }
}