// --------------------------------------------------------------
//  Copyright (c) 2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Extensibility;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace RetroFormats.Plugin.Workflow;

internal static class ServiceCollectionExtensions
{
    public static void AddWorkflowServices(this IServiceCollection services)
    {
        // The node resolves only IRetroRenderer, which is in-process on every platform, so unlike cd-rip there
        // is nothing host-specific to gate on.
        services.AddSingleton<IWorkflowNodeRegistration, RetroRenderNodeRegistration>();

        // Retro's export half: how a retro collection contributes the retro-render step that produces the WAVs
        // the shared encode node then reads (§12.7, R4). Absent this plugin, no contributor claims a retro
        // collection and the export menu entry simply is not there.
        services.AddSingleton<ICollectionExportContributor, RetroExportContributor>();
    }
}
