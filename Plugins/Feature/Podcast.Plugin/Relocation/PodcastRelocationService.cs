// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Podcast.Plugin.Data.Models;
using Podcast.Plugin.Data.Repository;
using Podcast.Plugin.Shared;

namespace Podcast.Plugin.Relocation;

/// <summary>
///     Turns "move this feed's downloads to another pool" into a submitted, durable, recoverable workflow: the
///     <c>file-copy → podcast-pointer-flip → podcast-cleanup</c> chain (§12.2), exclusive on the feed so two
///     moves of it can't interleave. The view model submits and lets the Workflows tab track it, rather than
///     running the copy inline. Replaces the bespoke <c>FileCopyService</c> move.
/// </summary>
internal interface IPodcastRelocationService
{
    /// <summary>
    ///     Submit a relocation of <paramref name="feedId" />'s downloads into <paramref name="newPoolId" />.
    ///     A no-op (nothing submitted) when the feed is missing or is already in that pool.
    /// </summary>
    Task SubmitAsync(Guid feedId, MediaPoolId newPoolId, CancellationToken cancellationToken = default);
}

internal sealed class PodcastRelocationService(
    IWorkflowEngine workflowEngine,
    IServiceScopeFactory scopeFactory) : IPodcastRelocationService
{
    public async Task SubmitAsync(Guid feedId, MediaPoolId newPoolId, CancellationToken cancellationToken = default)
    {
        PodcastFeed? feed;
        using (var scope = scopeFactory.CreateScope())
        {
            feed = await scope.ServiceProvider.GetRequiredService<IPodcastRepository>()
                .GetFeedAsync(feedId, cancellationToken);
        }

        if (feed is null || feed.DownloadPoolId == newPoolId)
        {
            return;
        }

        var oldPoolId = feed.DownloadPoolId;

        // copy → pointer-flip, then cleanup only when there was an old folder to remove (a feed never downloaded
        // has no prior pool). The old pool/dir are captured now, before the pointer-flip re-points the feed.
        var nodes = new List<WorkflowNodeDefinition>
        {
            new(FileCopyNodeParameters.NodeName, new FileCopyNodeParameters(
                PodcastRelocateDescriptorProvider.DescriptorKey,
                JsonSerializer.Serialize(new PodcastRelocatePayload(feedId, newPoolId)))),
            new(PodcastPointerFlipNode.LogicalName, new PodcastPointerFlipNodeParameters(feedId, newPoolId))
        };

        if (oldPoolId is { } old)
        {
            nodes.Add(new WorkflowNodeDefinition(
                PodcastCleanupNode.LogicalName,
                new PodcastCleanupNodeParameters(old, PodcastPaths.FeedDirRelative(feedId))));
        }

        await workflowEngine.SubmitAsync(
            new WorkflowDefinition(
                $"Relocate — {feed.Name}", [.. nodes], new WorkflowResourceKey(feedId.ToString())),
            cancellationToken);
    }
}