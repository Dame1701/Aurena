// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using Aurena.Core;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Podcast.Plugin.Data.Models;
using Podcast.Plugin.Data.Repository;
using Podcast.Plugin.Relocation;
using Podcast.Plugin.Shared;

namespace Podcast.Plugin.Tests;

// PodcastRelocateDescriptorProvider supplies the generic file-copy node with a feed's relocation file set: every
// file under its current download folder mapped into the same layout under the new pool. Tests use real temp
// files and a mocked repository/pool, mirroring how the album relocation descriptor is tested.
public sealed class PodcastRelocateDescriptorProviderTests : IDisposable
{
    private readonly IMediaPoolService _mediaPool = Substitute.For<IMediaPoolService>();
    private readonly IPodcastRepository _repository = Substitute.For<IPodcastRepository>();
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"aurena-podcast-reloc-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    private PodcastRelocateDescriptorProvider CreateProvider()
    {
        var provider = Substitute.For<IServiceProvider>();
        provider.GetService(typeof(IPodcastRepository)).Returns(_repository);
        var scope = Substitute.For<IServiceScope>();
        scope.ServiceProvider.Returns(provider);
        var factory = Substitute.For<IServiceScopeFactory>();
        factory.CreateScope().Returns(scope);
        return new PodcastRelocateDescriptorProvider(factory, _mediaPool);
    }

    private async Task<IReadOnlyList<WorkflowFileMapping>> ResolveAsync(
        Guid feedId, MediaPoolId newPoolId)
        => await CreateProvider()
            .Create(JsonSerializer.Serialize(new PodcastRelocatePayload(feedId, newPoolId)))
            .ResolveAsync(CancellationToken.None);

    [Fact]
    public async Task ResolveAsync_MapsEveryFileFromTheOldFolderIntoTheNewPool_PreservingStructure()
    {
        // Arrange — a feed downloaded into pool A with a nested file, moving to pool B.
        var feedId = Guid.NewGuid();
        var oldPool = MediaPoolId.Generate();
        var newPool = MediaPoolId.Generate();
        _repository.GetFeedAsync(feedId, Arg.Any<CancellationToken>())
            .Returns(new PodcastFeed
            {
                CollectionId = feedId,
                Name = "Show",
                FeedUrl = "u",
                DownloadPoolId = oldPool
            });

        var relative = PodcastPaths.FeedDirRelative(feedId);
        var oldDir = Path.Combine(_root, "A", relative);
        var newDir = Path.Combine(_root, "B", relative);
        Directory.CreateDirectory(Path.Combine(oldDir, "sub"));
        await File.WriteAllTextAsync(Path.Combine(oldDir, "ep1.mp3"), "1");
        await File.WriteAllTextAsync(Path.Combine(oldDir, "sub", "ep2.mp3"), "2");
        _mediaPool.Resolve(oldPool, relative).Returns(oldDir);
        _mediaPool.Resolve(newPool, relative).Returns(newDir);

        // Act
        var mappings = await ResolveAsync(feedId, newPool);

        // Assert — both files map from the old folder into the new one, sub-structure preserved.
        Assert.Equal(2, mappings.Count);
        Assert.Contains(mappings, m =>
            m.SourcePath == Path.Combine(oldDir, "ep1.mp3") && m.DestinationPath == Path.Combine(newDir, "ep1.mp3"));
        Assert.Contains(mappings, m =>
            m.SourcePath == Path.Combine(oldDir, "sub", "ep2.mp3") &&
            m.DestinationPath == Path.Combine(newDir, "sub", "ep2.mp3"));
    }

    [Fact]
    public async Task ResolveAsync_FeedWithNoDownloadPool_YieldsNothing()
    {
        var feedId = Guid.NewGuid();
        _repository.GetFeedAsync(feedId, Arg.Any<CancellationToken>())
            .Returns(new PodcastFeed
            {
                CollectionId = feedId,
                Name = "Show",
                FeedUrl = "u",
                DownloadPoolId = null
            });

        Assert.Empty(await ResolveAsync(feedId, MediaPoolId.Generate()));
    }

    [Fact]
    public async Task ResolveAsync_MissingFeed_YieldsNothing()
    {
        _repository.GetFeedAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((PodcastFeed?)null);

        Assert.Empty(await ResolveAsync(Guid.NewGuid(), MediaPoolId.Generate()));
    }
}