// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.Logging;

namespace Podcast.Plugin.Relocation;

/// <summary>The cleanup node's template: the feed's <i>old</i> pool and pool-relative folder, captured at submit.</summary>
internal sealed record PodcastCleanupNodeParameters(MediaPoolId OldPoolId, string OldDirRelative)
    : IWorkflowNodeParameters;

/// <summary>Identity for the podcast-cleanup node — its logical name + Workflows-tab display.</summary>
internal sealed class PodcastCleanupNodeIdentity() : NodeIdentity(
    "podcast-cleanup", new WorkflowNodeDisplay("Clean up", "Remove the feed's old folder once the move has landed", "Broom"));

/// <summary>
///     The relocation's final, best-effort step: remove the old folder now the copy and pointer-flip have moved
///     the feed. The old pool/dir are carried in the parameters (not re-derived) because the pointer-flip has
///     already re-pointed the feed at the new pool. A missing folder, or a file still held open (an episode
///     playing from the old location), is tolerated — this always reports <c>Succeeded</c> so a transient lock
///     never faults the workflow; a leftover folder is harmless.
/// </summary>
internal sealed class PodcastCleanupNode(
    IMediaPoolService mediaPoolService,
    ILogger<PodcastCleanupNode> logger)
    : WorkflowNode<PodcastCleanupNodeIdentity, PodcastCleanupNodeParameters>
{
    public override Task<WorkflowOutcome> StartAsync(
        IWorkflowNodeContext context, CancellationToken cancellationToken)
    {
        if (mediaPoolService.GetById(Parameters.OldPoolId) is not { } pool)
        {
            return Task.FromResult(WorkflowOutcome.Succeeded);
        }

        var oldDir = mediaPoolService.Resolve(Parameters.OldPoolId, Parameters.OldDirRelative);
        try
        {
            if (Directory.Exists(oldDir))
            {
                Directory.Delete(oldDir, recursive: true);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "[Podcast] Move succeeded but old folder '{OldDir}' could not be deleted", oldDir);
        }

        return Task.FromResult(WorkflowOutcome.Succeeded);
    }
}
