// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Albums.Plugin.Tracks;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Albums.Plugin.LoudnessAnalysis;

internal static class ServiceCollectionExtensions
{
    public static void AddLoudnessAnalysisServices(this IServiceCollection services)
    {
        services
            .AddSingleton<AnalyseLoudnessAction>()
            .AddSingleton<IAlbumContextAction>(sp => sp.GetRequiredService<AnalyseLoudnessAction>())
            .AddSingleton<LibraryLoudnessAnalyser>()
            .AddHostedService(sp => sp.GetRequiredService<LibraryLoudnessAnalyser>())
            .AddSingleton<ILoudnessGroupSource, AlbumLoudnessGroupSource>();
    }
}
