// --------------------------------------------------------------
//  Copyright (c) 2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RetroFormats.Plugin.Engine;

namespace RetroFormats.Plugin.Workflow;

/// <summary>Contributes the <c>retro-render</c> node to the engine's registry at boot (§7).</summary>
internal sealed class RetroRenderNodeRegistration : IWorkflowNodeRegistration
{
    public void Register(IWorkflowNodeRegistry registry) =>
        registry.Register(
            RetroRenderNode.LogicalName,
            new WorkflowNodeDisplay(
                "Render tunes",
                "Synthesise the tunes to raw audio",
                "Waveform"),
            sp => new RetroRenderNode(
                sp.GetRequiredService<IRetroRenderer>(),
                sp.GetRequiredService<ILogger<RetroRenderNode>>()));
}
