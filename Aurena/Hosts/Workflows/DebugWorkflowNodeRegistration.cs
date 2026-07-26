// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Workflow.Abstractions;

namespace Aurena.Hosts.Workflows;

/// <summary>
///     Registers the Phase-1 demo node under its several stage names so the debug "enqueue a fake workflow"
///     action reads like a real multi-stage workflow ("Write tags → Copy files → Clean up", plus a Finalise
///     stage on the failing demo). Drained
///     into the registry at engine boot (§7). Host-owned and used only by the debug action, so the engine
///     stays inert for real work until Phase 2 wires a real consumer.
/// </summary>
internal sealed class DebugWorkflowNodeRegistration : IWorkflowNodeRegistration
{
    public void Register(IWorkflowNodeRegistry registry)
    {
        registry.Register(
            "debug-write-tags",
            new WorkflowNodeDisplay("Write tags", "Write the album's metadata into its audio files", "TagSimple"),
            _ => new DebugWorkflowNode());

        registry.Register(
            "debug-copy",
            new WorkflowNodeDisplay("Copy files", "Copy the collection's files to their destination", "Copy"),
            _ => new DebugWorkflowNode());

        registry.Register(
            "debug-cleanup",
            new WorkflowNodeDisplay("Clean up", "Remove the album's old folder once the move has landed", "Broom"),
            _ => new DebugWorkflowNode());

        // The terminal stage of both demos. In the failing demo it also gives the failure two downstream nodes
        // rather than one — one faded card could read as a rendering quirk, two read as "the rest never ran".
        registry.Register(
            "debug-finalise",
            new WorkflowNodeDisplay("Finalise", "Reconcile the album once its files have landed", "CheckCircle"),
            _ => new DebugWorkflowNode());
    }
}
