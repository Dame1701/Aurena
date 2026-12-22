// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive;
using System.Reactive.Linq;
using Albums.Plugin.Albums;
using Albums.Plugin.Tracks;
using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.Core.TypedIds;
using Aurena.Extensibility;
using Aurena.UI;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using ReactiveUI;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Tests;

// The album menu's "Analyse loudness": what it hands the engine. The point of the action is a quick answer for
// one album while the long library scan grinds on in the background, so what it must NOT do is claim the scan's
// exclusive lane — that would queue it behind the very scan the user is trying to skip ahead of.
public sealed class AlbumAnalyseLoudnessCommandTests
{
    [Fact]
    public async Task AnalyseLoudness_doesNotClaimTheScanLane_soItRunsAlongsideALibraryScan()
    {
        var engine = Substitute.For<IWorkflowEngine>();

        await InvokeAsync(CreateViewModel(engine, AlbumId.Generate()));

        var submitted = Captured(engine);
        Assert.NotEqual(
            new WorkflowResourceKey(WorkflowResourceKeys.MediaLibraryScan), submitted.ExclusiveKey);
    }

    [Fact]
    public async Task AnalyseLoudness_isExclusiveOnTheAlbumItself_soADoubleClickCannotMeasureItTwiceAtOnce()
    {
        // Its own key, not the scan's: two runs of the same album serialise (the second waits), while a
        // different album — or a running scan — is unaffected. Concurrent duplicate measurement of one album
        // is pure waste; concurrency with anything else is the feature.
        var albumId = AlbumId.Generate();
        var engine = Substitute.For<IWorkflowEngine>();

        await InvokeAsync(CreateViewModel(engine, albumId));

        var key = Captured(engine).ExclusiveKey;
        Assert.NotNull(key);
        Assert.Contains(albumId.ToString(), key.ToString());
    }

    [Fact]
    public async Task AnalyseLoudness_submitsTheScopedNode_forcedOnThisAlbum()
    {
        var albumId = AlbumId.Generate();
        var engine = Substitute.For<IWorkflowEngine>();

        await InvokeAsync(CreateViewModel(engine, albumId));

        var node = Assert.Single(Captured(engine).Nodes);
        Assert.Equal(ScopedLoudnessAnalysisNodeParameters.NodeName, node.LogicalName);
        var parameters = Assert.IsType<ScopedLoudnessAnalysisNodeParameters>(node.Parameters);
        Assert.Equal(AlbumFacetMapper.Source, parameters.SourceId);
        Assert.Equal(albumId.ToString(), parameters.ScopeKey);
        Assert.True(parameters.Force);
    }

    private static WorkflowDefinition Captured(IWorkflowEngine engine) =>
        (WorkflowDefinition)engine.ReceivedCalls()
            .Single(c => c.GetMethodInfo().Name == nameof(IWorkflowEngine.SubmitAsync))
            .GetArguments()[0]!;

    private static async Task InvokeAsync(AlbumGridItemViewModel vm) =>
        await ((ReactiveCommand<Unit, Unit>)vm.AnalyseLoudnessCommand).Execute().FirstAsync();

    private static AlbumGridItemViewModel CreateViewModel(IWorkflowEngine engine, AlbumId albumId) =>
        new(
            Substitute.For<IAlbumArtworkCacheService>(),
            Substitute.For<IMediaPoolService>(),
            Substitute.For<IMemoryMessageBus>(),
            [],
            [],
            Substitute.For<IServiceScopeFactory>(),
            engine,
            Substitute.For<IFolderContentRemover>(),
            Models.AlbumSnapshot.From(new Models.Album(albumId, "Rumours")
            {
                Artist = "Fleetwood Mac",
                MediaPoolId = MediaPoolId.Generate(),
                DirectoryPath = "Fleetwood Mac/Rumours"
            }));
}