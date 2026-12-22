// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Podcast.Plugin.Data.Models;
using Podcast.Plugin.Data.Repository;
using Podcast.Plugin.Relocation;

namespace Podcast.Plugin.Tests;

// PodcastRelocationService turns "move this feed to another pool" into a submitted workflow: file-copy →
// podcast-pointer-flip → podcast-cleanup, exclusive on the feed. These pin the node list and admission key, the
// no-cleanup case for a never-downloaded feed, and the no-op cases (missing feed / already in the pool).
public sealed class PodcastRelocationServiceTests
{
    private readonly IWorkflowEngine _engine = Substitute.For<IWorkflowEngine>();
    private readonly IPodcastRepository _repository = Substitute.For<IPodcastRepository>();

    private PodcastRelocationService CreateService()
    {
        var provider = Substitute.For<IServiceProvider>();
        provider.GetService(typeof(IPodcastRepository)).Returns(_repository);
        var scope = Substitute.For<IServiceScope>();
        scope.ServiceProvider.Returns(provider);
        var factory = Substitute.For<IServiceScopeFactory>();
        factory.CreateScope().Returns(scope);
        return new PodcastRelocationService(_engine, factory);
    }

    private void HaveFeed(Guid feedId, MediaPoolId? downloadPool) =>
        _repository.GetFeedAsync(feedId, Arg.Any<CancellationToken>())
            .Returns(new PodcastFeed
            {
                CollectionId = feedId,
                Name = "Show",
                FeedUrl = "u",
                DownloadPoolId = downloadPool
            });

    [Fact]
    public async Task SubmitAsync_SubmitsCopyFlipCleanup_ExclusiveOnTheFeed()
    {
        var feedId = Guid.NewGuid();
        HaveFeed(feedId, MediaPoolId.Generate());
        var newPool = MediaPoolId.Generate();

        await CreateService().SubmitAsync(feedId, newPool);

        await _engine.Received(1).SubmitAsync(
            Arg.Is<WorkflowDefinition>(d =>
                d.Kind == "Relocate — Show" &&
                d.ExclusiveKey == new WorkflowResourceKey(feedId.ToString()) &&
                d.Nodes.Length == 3 &&
                d.Nodes[0].LogicalName == FileCopyNodeParameters.NodeName &&
                d.Nodes[1].LogicalName == PodcastPointerFlipNode.LogicalName &&
                d.Nodes[2].LogicalName == PodcastCleanupNode.LogicalName),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SubmitAsync_FeedNeverDownloaded_OmitsTheCleanupNode()
    {
        // No old pool → no old folder to remove, so the chain is just copy → pointer-flip.
        var feedId = Guid.NewGuid();
        HaveFeed(feedId, null);

        await CreateService().SubmitAsync(feedId, MediaPoolId.Generate());

        await _engine.Received(1).SubmitAsync(
            Arg.Is<WorkflowDefinition>(d =>
                d.Nodes.Length == 2 &&
                d.Nodes[0].LogicalName == FileCopyNodeParameters.NodeName &&
                d.Nodes[1].LogicalName == PodcastPointerFlipNode.LogicalName),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SubmitAsync_AlreadyInTargetPool_IsANoOp()
    {
        var feedId = Guid.NewGuid();
        var pool = MediaPoolId.Generate();
        HaveFeed(feedId, pool);

        await CreateService().SubmitAsync(feedId, pool);

        await _engine.DidNotReceive().SubmitAsync(Arg.Any<WorkflowDefinition>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SubmitAsync_MissingFeed_IsANoOp()
    {
        _repository.GetFeedAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((PodcastFeed?)null);

        await CreateService().SubmitAsync(Guid.NewGuid(), MediaPoolId.Generate());

        await _engine.DidNotReceive().SubmitAsync(Arg.Any<WorkflowDefinition>(), Arg.Any<CancellationToken>());
    }
}