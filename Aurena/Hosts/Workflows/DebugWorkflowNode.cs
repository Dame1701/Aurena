// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Workflow.Abstractions;

namespace Aurena.Hosts.Workflows;

/// <summary>The typed template for the Phase-1 demo node: how many advisory steps to walk, and how slowly.</summary>
/// <param name="Fails">
///     When true the node gives up halfway through its steps and reports <see cref="WorkflowOutcome.Faulted" />,
///     so the debug "failing workflow" action can show the tab's failure states — the red node and the faded
///     downstream ones that never ran. Terminal rather than <see cref="WorkflowOutcome.Failed" /> deliberately:
///     a retried node would take the demo through the retry ceiling before settling.
/// </param>
internal sealed record DebugWorkflowParameters(
    int Steps,
    int StepDelayMilliseconds,
    bool Fails = false) : IWorkflowNodeParameters;

/// <summary>
///     A do-nothing node that just reports advisory progress over a few seconds, then succeeds. It exists only
///     so the "enqueue a fake workflow" debug action (§12.5, §14) drives real rows through stages/percentages on
///     the Workflows tab before any real consumer exists. Registered under several logical names so a demo
///     workflow reads like a real multi-stage one ("Writing tags → Copying files → Cleaning up").
/// </summary>
internal sealed class DebugWorkflowNode : WorkflowNode<DebugWorkflowParameters>
{
    public override async Task<WorkflowOutcome> StartAsync(
        IWorkflowNodeContext context, CancellationToken cancellationToken)
    {
        var steps = Math.Max(1, Parameters.Steps);
        var failAfter = Parameters.Fails ? Math.Max(1, steps / 2) : int.MaxValue;

        for (var completed = 1; completed <= steps; completed++)
        {
            await Task.Delay(Parameters.StepDelayMilliseconds, cancellationToken);
            context.ReportProgress(WorkflowNodeProgress.ForItems(completed, steps));

            if (completed >= failAfter)
            {
                return WorkflowOutcome.Faulted;
            }
        }

        return WorkflowOutcome.Succeeded;
    }
}
