// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Workflow.Abstractions;

namespace Aurena.UI;

/// <summary>Identity for the scan-pool node — its logical name + Workflows-tab display.</summary>
internal sealed class ScanPoolNodeIdentity() : NodeIdentity(
    ScanPoolNodeParameters.NodeName,
    new WorkflowNodeDisplay(
        "Scan library", "Walk the selected media pools and reconcile the library against disk",
        "MagnifyingGlass"));

/// <summary>
///     Runs the library scan as a recoverable workflow node. It wraps the existing
///     <see cref="IMediaScanCoordinator" />'s single directory walk — which reconciles the database against
///     what is on disk (adding, updating and pruning) — so the whole scan gains the engine's cancellation,
///     crash-recovery and Workflows-tab visibility, and can be followed in the same workflow by the artwork
///     sweep (§12.4).
///     <para>
///         <c>Start</c> is idempotent by construction: a scan reconciles the library against disk, so a retry
///         or crash-recovery simply re-walks and re-reconciles to the same result. The coordinator still
///         publishes its own fine-grained per-file progress and found-item events, which the Scan tab renders;
///         the aggregated problems it hits ride a <see cref="MediaScanCompletedEvent" /> to the tab's banner,
///         since a node cannot return them the way the old awaited call did.
///     </para>
/// </summary>
internal sealed class ScanPoolNode(IMediaScanCoordinator coordinator, IMemoryMessageBus messageBus)
    : WorkflowNode<ScanPoolNodeIdentity, ScanPoolNodeParameters>
{
    private const string ProgressMessage = "Scanning the media library…";

    public override async Task<WorkflowOutcome> StartAsync(
        IWorkflowNodeContext context, CancellationToken cancellationToken)
    {
        context.ReportProgress(new WorkflowNodeProgress(0d, 0, 0, ProgressMessage));

        // Bridge the coordinator's own per-file scan events into node progress, so the Workflows tab shows the
        // scan advancing (the Scan tab renders the same events itself). MediaScanStartedEvent carries the file
        // total; each MediaScanProgressEvent is one more file processed — published inline on the single walk
        // thread, so the tick handler runs serially. The engine throttles ReportProgress, so a per-file call is
        // fine even on a large library.
        var total = 0;
        var processed = 0;
        using var startedSubscription =
            messageBus.Subscribe<MediaScanStartedEvent>(e => Volatile.Write(ref total, e.Total));
        using var progressSubscription = messageBus.Subscribe<MediaScanProgressEvent>(_ =>
            context.ReportProgress(WorkflowNodeProgress.ForItems(
                Interlocked.Increment(ref processed), Volatile.Read(ref total), ProgressMessage)));

        var errors = await coordinator.ScanAsync(Parameters.PoolIds, cancellationToken);
        messageBus.Publish(new MediaScanCompletedEvent([.. errors]));

        // The coordinator treats cancellation as a normal exit (it still completes and prunes what it walked),
        // so surface a tripped token as Cancelled rather than a false Succeeded.
        cancellationToken.ThrowIfCancellationRequested();
        return WorkflowOutcome.Succeeded;
    }
}