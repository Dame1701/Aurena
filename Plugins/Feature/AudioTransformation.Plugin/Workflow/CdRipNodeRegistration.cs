// --------------------------------------------------------------
//  Copyright (c) 2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using AudioTransformation.Plugin.CdRipper;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AudioTransformation.Plugin.Workflow;

/// <summary>Contributes the <c>cd-rip</c> node to the engine's registry at boot (§7).</summary>
internal sealed class CdRipNodeRegistration : IWorkflowNodeRegistration
{
    public void Register(IWorkflowNodeRegistry registry) =>
        registry.Register(
            CdRipNode.LogicalName,
            new WorkflowNodeDisplay(
                "Rip CD",
                "Read the disc's tracks to raw audio",
                "Disc"),
            sp => new CdRipNode(
                sp.GetRequiredService<IDiscService>(),
                sp.GetRequiredService<ILogger<CdRipNode>>()));
}
