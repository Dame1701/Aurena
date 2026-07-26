// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aurena.Workflow.Execution;

/// <summary>
///     Contributes the engine's own generic <see cref="FileCopyNode" /> to the registry at boot. The factory
///     resolves the registered descriptor providers from the executor's per-workflow scope, so the copy node
///     can build whichever descriptor its parameters name.
/// </summary>
internal sealed class FileCopyNodeRegistration : IWorkflowNodeRegistration
{
    public void Register(IWorkflowNodeRegistry registry) =>
        registry.Register(
            FileCopyNode.LogicalName,
            new WorkflowNodeDisplay(
                "Copy files",
                "Copy the collection's files to their destination",
                "Copy"),
            sp => new FileCopyNode(
                sp.GetRequiredService<IEnumerable<IFileCollectionDescriptorProvider>>(),
                sp.GetRequiredService<WorkflowEngineOptions>(),
                sp.GetRequiredService<ILogger<FileCopyNode>>()));
}
