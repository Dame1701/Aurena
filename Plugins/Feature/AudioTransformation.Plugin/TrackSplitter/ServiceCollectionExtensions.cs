// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.UI;
using Microsoft.Extensions.DependencyInjection;

namespace AudioTransformation.Plugin.TrackSplitter;

internal static class ServiceCollectionExtensions
{
    public static void AddTrackSplitterServices(this IServiceCollection services)
    {
        services
            .AddSingleton<SilenceDetectionService>()
            .AddSingleton<TrackExtractionService>()
            .AddSingleton<TrackPreviewService>()
            .AddSingleton<TrackSplitterViewModel>()
            .AddSingleton<TrackSplitterPluginViewModel>()
            .AddSingleton<MediaPluginViewModel>(sp => sp.GetRequiredService<TrackSplitterPluginViewModel>())
            .AddSingleton<ITrackContextAction>(sp => new ExtractTracksAction(
                sp.GetRequiredService<TrackSplitterViewModel>(),
                sp.GetRequiredService<IMediaPoolService>(),
                sp.GetRequiredService<IMemoryMessageBus>()));
    }
}