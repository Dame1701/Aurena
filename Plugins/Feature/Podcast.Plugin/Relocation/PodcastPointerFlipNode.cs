// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.Logging;
using Podcast.Plugin.Data;
using Podcast.Plugin.Data.Repository;
using Podcast.Plugin.Events;
using Podcast.Plugin.Shared;

namespace Podcast.Plugin.Relocation;

/// <summary>The pointer-flip node's template: which feed, and the pool its downloads now live in.</summary>
internal sealed record PodcastPointerFlipNodeParameters(Guid FeedId, MediaPoolId NewPoolId)
    : IWorkflowNodeParameters;

/// <summary>Identity for the podcast-pointer-flip node — its logical name + Workflows-tab display.</summary>
internal sealed class PodcastPointerFlipNodeIdentity() : NodeIdentity(
    "podcast-pointer-flip", new WorkflowNodeDisplay("Update location", "Point the feed's episodes at their new folder", "MapPin"));

/// <summary>
///     The relocation's commit / linearisation point: after the copy has landed every episode at the new pool's
///     folder, this makes the DB point there — it re-points each episode's <c>LocalPath</c> and the feed's
///     <c>DownloadPoolId</c> via the existing <see cref="IPodcastRepository.RelocateFeedAsync" /> (the same
///     re-point the synchronous move used), then publishes <see cref="PodcastLibraryUpdatedEvent" /> so the grid
///     reloads at the new location. Until this succeeds the pointer matches the old folder, so playback keeps
///     working there.
/// </summary>
internal sealed class PodcastPointerFlipNode(
    IPodcastRepository repository,
    IUnitOfWork<PodcastContext> unitOfWork,
    IMediaPoolService mediaPoolService,
    IMemoryMessageBus messageBus,
    ILogger<PodcastPointerFlipNode> logger)
    : WorkflowNode<PodcastPointerFlipNodeIdentity, PodcastPointerFlipNodeParameters>
{
    public override async Task<WorkflowOutcome> StartAsync(
        IWorkflowNodeContext context, CancellationToken cancellationToken)
    {
        var feed = await repository.GetFeedAsync(Parameters.FeedId, cancellationToken);
        if (feed is null)
        {
            logger.LogError("Feed relocation pointer-flip: feed {FeedId} not found; faulting", Parameters.FeedId);
            return WorkflowOutcome.Faulted;
        }

        // Episodes keep their file names within the feed folder, so each one's new location is the target folder
        // plus its file name.
        var newDir = mediaPoolService.Resolve(Parameters.NewPoolId, PodcastPaths.FeedDirRelative(Parameters.FeedId));
        var newLocalPaths = feed.Episodes
            .Where(e => e.LocalPath is { Length: > 0 })
            .ToDictionary(e => e.Id, e => Path.Combine(newDir, Path.GetFileName(e.LocalPath!)));

        await repository.RelocateFeedAsync(Parameters.FeedId, Parameters.NewPoolId, newLocalPaths, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        messageBus.Publish(new PodcastLibraryUpdatedEvent());
        return WorkflowOutcome.Succeeded;
    }
}
