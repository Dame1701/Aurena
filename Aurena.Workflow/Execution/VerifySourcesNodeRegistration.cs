// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aurena.Workflow.Execution;

/// <summary>
///     Contributes the engine's <see cref="VerifySourcesNode" /> to the registry at boot (§7). Labelled
///     "Source" rather than after the check it performs: on the diagram it is the step the files come <i>from</i>,
///     and that is what the card needs to say at a glance.
/// </summary>
internal sealed class VerifySourcesNodeRegistration : IWorkflowNodeRegistration
{
    public void Register(IWorkflowNodeRegistry registry) =>
        registry.Register(
            VerifySourcesNode.LogicalName,
            new WorkflowNodeDisplay(
                "Source",
                "The files being drawn from, checked to be still in place",
                "MusicNotes"),
            sp => new VerifySourcesNode(sp.GetRequiredService<ILogger<VerifySourcesNode>>()));
}
