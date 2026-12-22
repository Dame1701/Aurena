// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Events;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.Logging;

namespace Albums.Plugin.Albums;

/// <summary>Identity for the album-finalise node — its logical name + Workflows-tab display.</summary>
internal sealed class AlbumFinaliseNodeIdentity() : NodeIdentity(
    "album-finalise", new WorkflowNodeDisplay("Finalise", "Reconcile the album once its files have landed", "CheckCircle"));

/// <summary>
///     The closing node of a producing workflow (§9.3's "end-of-rip rescan"): it announces that the folder is
///     complete, so the library reconciles the album against what actually landed, indexes it for search, and
///     fetches its artwork.
///     <para>
///         It publishes rather than doing the work itself because that work belongs to
///         <see cref="AlbumCommandHandler.OnAlbumRipCompletedAsync" />, which runs on the album subscriber's
///         serial lane alongside every other write to the same DB and cache. Reconciliation is deliberately
///         fire-and-forget — the node's job is to raise the flag, not to wait for the rescan — which is exactly
///         what the ViewModel used to do before the rip became a workflow.
///     </para>
///     <para>
///         This is a node rather than a UI callback so it survives a restart: a rip recovered by the engine
///         still finalises, whereas a callback would need the Ripper tab to still be attached.
///     </para>
/// </summary>
internal sealed class AlbumFinaliseNode(
    IMediaPoolService mediaPoolService,
    IMemoryMessageBus messageBus,
    ILogger<AlbumFinaliseNode> logger) : WorkflowNode<AlbumFinaliseNodeIdentity, AlbumFinaliseNodeParameters>
{

    public override Task<WorkflowOutcome> StartAsync(
        IWorkflowNodeContext context, CancellationToken cancellationToken)
    {
        if (mediaPoolService.GetById(Parameters.MediaPoolId) is null)
        {
            // The pool went away mid-workflow; the files are unreachable, so there is nothing to reconcile.
            logger.LogError(
                "Album finalise: media pool {MediaPoolId} not found; faulting", Parameters.MediaPoolId);
            return Task.FromResult(WorkflowOutcome.Faulted);
        }

        var absoluteDirectory = mediaPoolService.Resolve(Parameters.MediaPoolId, Parameters.DirectoryPath);
        messageBus.Publish(new AlbumRipCompletedEvent(absoluteDirectory, Parameters.MediaPoolId));

        context.ReportProgress(WorkflowNodeProgress.ForItems(1, 1, "Finalising album"));
        return Task.FromResult(WorkflowOutcome.Succeeded);
    }
}