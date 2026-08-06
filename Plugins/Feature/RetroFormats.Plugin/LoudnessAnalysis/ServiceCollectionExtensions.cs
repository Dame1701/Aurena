// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace RetroFormats.Plugin.LoudnessAnalysis;

internal static class ServiceCollectionExtensions
{
    public static void AddLoudnessAnalysisServices(this IServiceCollection services)
    {
        services
            .AddSingleton<RetroLibraryLoudnessAnalyser>()
            .AddHostedService(sp => sp.GetRequiredService<RetroLibraryLoudnessAnalyser>())
            .AddSingleton<ILoudnessGroupSource, RetroLoudnessGroupSource>();
    }
}
