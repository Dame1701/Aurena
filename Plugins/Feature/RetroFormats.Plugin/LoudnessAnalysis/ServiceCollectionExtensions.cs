// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace RetroFormats.Plugin.LoudnessAnalysis;

internal static class ServiceCollectionExtensions
{
    public static void AddLoudnessAnalysisServices(this IServiceCollection services)
    {
        services.AddSingleton<ILoudnessGroupSource, RetroLoudnessGroupSource>();
    }
}