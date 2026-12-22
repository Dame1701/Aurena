// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using Aurena.Core;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Podcast.Plugin.Relocation;

namespace Podcast.Plugin.Tests;

// PodcastCleanupNode is the relocation's final best-effort step: delete the feed's old folder. These pin that it
// removes the folder, and that a missing folder or an unresolvable pool still reports Succeeded (a leftover
// folder is harmless — it must never fault the workflow).
public sealed class PodcastCleanupNodeTests : IDisposable
{
    private const string RelativeDir = "Podcasts/feed";

    private readonly IMediaPoolService _mediaPool = Substitute.For<IMediaPoolService>();
    private readonly MediaPoolId _poolId = MediaPoolId.Generate();
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"aurena-podcast-cleanup-{Guid.NewGuid():N}");

    public PodcastCleanupNodeTests()
    {
        _mediaPool.GetById(_poolId).Returns(new MediaPool
        {
            Id = _poolId,
            Name = "P",
            RootPath = _root
        });
        _mediaPool.Resolve(_poolId, RelativeDir).Returns(Path.Combine(_root, RelativeDir));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    private PodcastCleanupNode CreateBoundNode(MediaPoolId poolId, string relativeDir)
    {
        var node = new PodcastCleanupNode(_mediaPool, NullLogger<PodcastCleanupNode>.Instance);
        ((IParameterisedWorkflowNode)node).BindParameters(
            JsonSerializer.Serialize(new PodcastCleanupNodeParameters(poolId, relativeDir)));
        return node;
    }

    private async Task<WorkflowOutcome> RunAsync(MediaPoolId poolId, string relativeDir)
        => await CreateBoundNode(poolId, relativeDir)
            .StartAsync(Substitute.For<IWorkflowNodeContext>(), CancellationToken.None);

    [Fact]
    public async Task StartAsync_RemovesTheOldFolder_AndSucceeds()
    {
        var oldDir = Path.Combine(_root, RelativeDir);
        Directory.CreateDirectory(oldDir);
        await File.WriteAllTextAsync(Path.Combine(oldDir, "ep.mp3"), "x");

        var outcome = await RunAsync(_poolId, RelativeDir);

        Assert.Equal(WorkflowOutcome.Succeeded, outcome);
        Assert.False(Directory.Exists(oldDir));
    }

    [Fact]
    public async Task StartAsync_MissingFolder_StillSucceeds()
        => Assert.Equal(WorkflowOutcome.Succeeded, await RunAsync(_poolId, RelativeDir));

    [Fact]
    public async Task StartAsync_UnresolvablePool_StillSucceeds()
        => Assert.Equal(WorkflowOutcome.Succeeded, await RunAsync(MediaPoolId.Generate(), RelativeDir));
}