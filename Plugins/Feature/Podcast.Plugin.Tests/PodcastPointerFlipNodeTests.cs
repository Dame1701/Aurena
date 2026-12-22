// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Podcast.Plugin.Data.Models;
using Podcast.Plugin.Data.Repository;
using Podcast.Plugin.Events;
using Podcast.Plugin.Relocation;
using Podcast.Plugin.Shared;

namespace Podcast.Plugin.Tests;

// PodcastPointerFlipNode is the relocation's commit point: after the copy, it re-points the feed's episodes and
// its DownloadPoolId at the new pool via the existing RelocateFeedAsync, then publishes PodcastLibraryUpdatedEvent
// so the grid reloads. These pin the re-point map, the commit, the notification, and the feed-missing fault.
public sealed class PodcastPointerFlipNodeTests
{
    private readonly IMemoryMessageBus _bus = Substitute.For<IMemoryMessageBus>();
    private readonly IMediaPoolService _mediaPool = Substitute.For<IMediaPoolService>();
    private readonly IPodcastRepository _repository = Substitute.For<IPodcastRepository>();
    private readonly IUnitOfWork<PodcastContext> _unitOfWork = Substitute.For<IUnitOfWork<PodcastContext>>();

    private PodcastPointerFlipNode CreateBoundNode(Guid feedId, MediaPoolId newPoolId)
    {
        var node = new PodcastPointerFlipNode(
            _repository, _unitOfWork, _mediaPool, _bus, NullLogger<PodcastPointerFlipNode>.Instance);
        ((IParameterisedWorkflowNode)node).BindParameters(
            JsonSerializer.Serialize(new PodcastPointerFlipNodeParameters(feedId, newPoolId)));
        return node;
    }

    [Fact]
    public async Task StartAsync_RepointsEpisodesAndPool_Commits_Notifies_AndSucceeds()
    {
        // Arrange — a feed with one downloaded episode, moving to a new pool.
        var feedId = Guid.NewGuid();
        var newPool = MediaPoolId.Generate();
        var episode = new PodcastEpisode
        {
            FeedId = feedId,
            Name = "Ep",
            LocalPath = "/old/Podcasts/f/ep1.mp3"
        };
        var feed = new PodcastFeed
        {
            CollectionId = feedId,
            Name = "Show",
            FeedUrl = "u"
        };
        feed.Episodes.Add(episode);
        _repository.GetFeedAsync(feedId, Arg.Any<CancellationToken>()).Returns(feed);
        var newDir = Path.Combine("/new", PodcastPaths.FeedDirRelative(feedId));
        _mediaPool.Resolve(newPool, PodcastPaths.FeedDirRelative(feedId)).Returns(newDir);

        // Act
        var outcome = await CreateBoundNode(feedId, newPool)
            .StartAsync(Substitute.For<IWorkflowNodeContext>(), CancellationToken.None);

        // Assert — the episode is re-pointed under the new folder (name preserved), committed, and announced.
        Assert.Equal(WorkflowOutcome.Succeeded, outcome);
        await _repository.Received(1).RelocateFeedAsync(
            feedId, newPool,
            Arg.Is<IReadOnlyDictionary<TrackId, string>>(m =>
                m.Count == 1 && m[episode.Id] == Path.Combine(newDir, "ep1.mp3")),
            Arg.Any<CancellationToken>());
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        _bus.Received(1).Publish(Arg.Any<PodcastLibraryUpdatedEvent>());
    }

    [Fact]
    public async Task StartAsync_FeedDeleted_Faults()
    {
        _repository.GetFeedAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((PodcastFeed?)null);

        var outcome = await CreateBoundNode(Guid.NewGuid(), MediaPoolId.Generate())
            .StartAsync(Substitute.For<IWorkflowNodeContext>(), CancellationToken.None);

        Assert.Equal(WorkflowOutcome.Faulted, outcome);
        await _repository.DidNotReceive().RelocateFeedAsync(
            Arg.Any<Guid>(), Arg.Any<MediaPoolId>(),
            Arg.Any<IReadOnlyDictionary<TrackId, string>>(), Arg.Any<CancellationToken>());
    }
}