// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Text.Json;
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.Models;
using Aurena.Core.Streaming;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using Aurena.Workflow.Execution;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aurena.Workflow.Tests;

// The scope-scoped loudness node analyses one collection asked for by a context menu. It picks the single
// registered source owning the parameters' source id, hands it the opaque scope key, and measures whatever
// that source returns — so it names no domain concept and never bothers the other sources.
public sealed class ScopedLoudnessAnalysisNodeTests
{
    private static readonly SourceId AlbumSource = (SourceId)new Guid("4acbfecd-1114-4813-afeb-220fc1ab263f");
    private static readonly SourceId RetroSource = (SourceId)new Guid("f347d0d8-7034-46fd-ac2d-4ffb6018df56");

    [Fact]
    public async Task StartAsync_measures_only_the_scope_of_the_source_owning_the_parameters_source_id()
    {
        // Arrange — two sources; only the album one owns the parameters' source id, so only its groups are
        // measured and the retro source is never asked (its scope key would mean nothing to it anyway).
        var albumTrack = TrackId.Generate();
        var retroTrack = TrackId.Generate();
        var store = new FakeStore();
        var measurer = Measurer(store);

        var albumSource = new FakeGroupSource(AlbumSource, new LoudnessAnalysisGroup(
            AlbumSource, [new LoudnessAnalysisTrack(albumTrack, "/album/a.flac", TimeSpan.FromSeconds(180))]));
        var retroSource = new FakeGroupSource(RetroSource, new LoudnessAnalysisGroup(
            RetroSource, [new LoudnessAnalysisTrack(retroTrack, "tune.sid", TimeSpan.FromSeconds(90))]));

        // Retro is registered first, so a node that just took the first source would measure the wrong one.
        var node = Node(measurer, [retroSource, albumSource], new ScopedLoudnessAnalysisNodeParameters(
            AlbumSource, "alb-8a1d1a3f-2b6e-4a1f-9f77-1c3a9a4c0e11", true));

        // Act
        var outcome = await node.StartAsync(new NoopContext(), CancellationToken.None);

        // Assert
        Assert.Equal(WorkflowOutcome.Succeeded, outcome);
        Assert.True(store.Stored.ContainsKey((AlbumSource, albumTrack)));
        Assert.False(store.Stored.ContainsKey((RetroSource, retroTrack)));
        Assert.Null(retroSource.RequestedScope);
    }

    [Fact]
    public async Task StartAsync_hands_the_owning_source_its_scope_key_and_force_flag()
    {
        // The key is opaque to the engine — whatever the submitter put in the parameters must arrive at the
        // source unchanged (through the JSON round-trip), along with the force flag an explicit request sets.
        var store = new FakeStore();
        var source = new FakeGroupSource(AlbumSource);

        var node = Node(Measurer(store), [source], new ScopedLoudnessAnalysisNodeParameters(
            AlbumSource, "alb-8a1d1a3f-2b6e-4a1f-9f77-1c3a9a4c0e11", true));

        await node.StartAsync(new NoopContext(), CancellationToken.None);

        Assert.Equal("alb-8a1d1a3f-2b6e-4a1f-9f77-1c3a9a4c0e11", source.RequestedScope?.Key);
        Assert.True(source.RequestedScope?.Force);
    }

    [Fact]
    public async Task StartAsync_reports_progress_over_the_scope_alone()
    {
        // No resume offset here (unlike the pool node): the action is about this one collection, so 1-of-2
        // means one of its two tracks — not a percentage of some larger pool the source also reports.
        var store = new FakeStore();
        var group = new LoudnessAnalysisGroup(AlbumSource,
        [
            new LoudnessAnalysisTrack(TrackId.Generate(), "/1.flac", TimeSpan.FromSeconds(100)),
            new LoudnessAnalysisTrack(TrackId.Generate(), "/2.flac", TimeSpan.FromSeconds(100))
        ]);
        // The source reports a larger eligible total (the whole collection, already-done tracks included);
        // the scoped node must not turn that into a resume baseline the way the pool node does.
        var source = new FakeGroupSource(AlbumSource, 9, group);

        var node = Node(Measurer(store), [source], new ScopedLoudnessAnalysisNodeParameters(AlbumSource, "alb-x"));

        var context = new CapturingContext();
        await node.StartAsync(context, CancellationToken.None);

        // The measurer's leading 0 is its resume baseline — zero here, which is the point: nothing is
        // counted as already done, and the denominator is the scope's 2 rather than the source's wider 9.
        Assert.All(context.Reports, r => Assert.Equal(2, r.TotalItems));
        Assert.Equal([0, 1, 2], context.Reports.Select(r => r.CompletedItems));
    }

    [Fact]
    public async Task StartAsync_succeeds_and_writes_nothing_when_no_source_claims_the_source_id()
    {
        // The plugin that owned this source id is not installed — its absence removes the analysis, not the
        // workflow's correctness. (A stale queued workflow after uninstalling a plugin lands exactly here.)
        var store = new FakeStore();
        var retroSource = new FakeGroupSource(RetroSource, new LoudnessAnalysisGroup(
            RetroSource, [new LoudnessAnalysisTrack(TrackId.Generate(), "tune.sid", TimeSpan.FromSeconds(90))]));

        var node = Node(Measurer(store), [retroSource], new ScopedLoudnessAnalysisNodeParameters(AlbumSource, "alb-x"));

        var outcome = await node.StartAsync(new NoopContext(), CancellationToken.None);

        Assert.Equal(WorkflowOutcome.Succeeded, outcome);
        Assert.Empty(store.Stored);
        Assert.Null(retroSource.RequestedScope);
    }

    [Fact]
    public async Task StartAsync_succeeds_and_writes_nothing_when_the_scope_yields_no_groups()
    {
        // The collection was deleted between submit and run, or is already fully deep-analysed on a
        // non-forced request: an outcome, not a fault.
        var store = new FakeStore();
        var source = new FakeGroupSource(AlbumSource);

        var node = Node(Measurer(store), [source], new ScopedLoudnessAnalysisNodeParameters(AlbumSource, "alb-x"));

        var outcome = await node.StartAsync(new NoopContext(), CancellationToken.None);

        Assert.Equal(WorkflowOutcome.Succeeded, outcome);
        Assert.Empty(store.Stored);
    }

    [Fact]
    public async Task StartAsync_announces_the_start_with_its_workflow_id()
    {
        // The collection's own detail footer follows this run's progress, and the status stream identifies
        // workflows only by id — so the start has to name both the scope and the workflow carrying it.
        var bus = new CapturingBus();
        var source = new FakeGroupSource(AlbumSource, new LoudnessAnalysisGroup(
            AlbumSource, [new LoudnessAnalysisTrack(TrackId.Generate(), "/a.flac", TimeSpan.FromSeconds(90))]));

        var node = Node(
            Measurer(new FakeStore()), [source],
            new ScopedLoudnessAnalysisNodeParameters(AlbumSource, "alb-x", true), bus);

        var context = new IdentifiedContext();
        await node.StartAsync(context, CancellationToken.None);

        var started = Assert.Single(bus.PublishedOf<ScopedLoudnessAnalysisStartedEvent>());
        Assert.Equal(AlbumSource, started.SourceId);
        Assert.Equal("alb-x", started.ScopeKey);
        Assert.Equal(context.WorkflowId, started.WorkflowId);
    }

    [Fact]
    public async Task StartAsync_announces_the_start_before_measuring_anything()
    {
        // The footer has to light as the run begins, not once it is over — so the announcement precedes the
        // work, and a cancelled run that never completes has still been seen to start.
        var bus = new CapturingBus();
        var source = new FakeGroupSource(AlbumSource, new LoudnessAnalysisGroup(
            AlbumSource, [new LoudnessAnalysisTrack(TrackId.Generate(), "/a.flac", TimeSpan.FromSeconds(90))]));

        var node = Node(
            Measurer(new FakeStore()), [source],
            new ScopedLoudnessAnalysisNodeParameters(AlbumSource, "alb-x", true), bus);

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => node.StartAsync(new NoopContext(), cancelled.Token));

        Assert.Single(bus.PublishedOf<ScopedLoudnessAnalysisStartedEvent>());
        Assert.Empty(bus.PublishedOf<ScopedLoudnessAnalysisCompletedEvent>());
    }

    [Fact]
    public async Task StartAsync_announces_completion_carrying_the_scope_it_was_given()
    {
        // The submitting plugin's "your request is done" signal — it flashes the collection's artwork on it.
        // The (source, scope) pair goes back out exactly as it came in, since only that plugin can read it.
        var bus = new CapturingBus();
        var source = new FakeGroupSource(AlbumSource, new LoudnessAnalysisGroup(
            AlbumSource, [new LoudnessAnalysisTrack(TrackId.Generate(), "/a.flac", TimeSpan.FromSeconds(90))]));

        var node = Node(
            Measurer(new FakeStore()), [source],
            new ScopedLoudnessAnalysisNodeParameters(AlbumSource, "alb-x", true), bus);

        await node.StartAsync(new NoopContext(), CancellationToken.None);

        var completed = Assert.Single(bus.PublishedOf<ScopedLoudnessAnalysisCompletedEvent>());
        Assert.Equal(AlbumSource, completed.SourceId);
        Assert.Equal("alb-x", completed.ScopeKey);
    }

    [Fact]
    public async Task StartAsync_announces_completion_even_when_nothing_needed_measuring()
    {
        // An already-analysed collection (or one deleted between submit and run) still finished the run the
        // user asked for — the flash acknowledges the action, exactly as a rescan that changed nothing does.
        var bus = new CapturingBus();
        var source = new FakeGroupSource(AlbumSource); // yields no groups

        var node = Node(
            Measurer(new FakeStore()), [source],
            new ScopedLoudnessAnalysisNodeParameters(AlbumSource, "alb-x"), bus);

        await node.StartAsync(new NoopContext(), CancellationToken.None);

        Assert.Single(bus.PublishedOf<ScopedLoudnessAnalysisCompletedEvent>());
    }

    [Fact]
    public async Task StartAsync_announces_nothing_when_the_run_is_cancelled()
    {
        // A cancelled run did not complete, so no acknowledgement: the artwork must not flash "done" for work
        // the user stopped. The cancellation propagates out of the node as the engine expects.
        var bus = new CapturingBus();
        var source = new FakeGroupSource(AlbumSource, new LoudnessAnalysisGroup(
            AlbumSource, [new LoudnessAnalysisTrack(TrackId.Generate(), "/a.flac", TimeSpan.FromSeconds(90))]));

        var node = Node(
            Measurer(new FakeStore()), [source],
            new ScopedLoudnessAnalysisNodeParameters(AlbumSource, "alb-x", true), bus);

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => node.StartAsync(new NoopContext(), cancelled.Token));

        Assert.Empty(bus.PublishedOf<ScopedLoudnessAnalysisCompletedEvent>());
    }

    private static LoudnessGroupMeasurer Measurer(FakeStore store)
        => new(
            new FakeAnalyser(new LoudnessMeasurement(-5.0, 0.8, -13.0, -18.0)),
            store,
            [],
            new CapturingBus(),
            new MediaScanSettings(),
            NullLogger<LoudnessGroupMeasurer>.Instance);

    private static ScopedLoudnessAnalysisNode Node(
        LoudnessGroupMeasurer measurer,
        IEnumerable<ILoudnessGroupSource> sources,
        ScopedLoudnessAnalysisNodeParameters parameters,
        CapturingBus? bus = null)
    {
        var node = new ScopedLoudnessAnalysisNode(measurer, sources, bus ?? new CapturingBus());
        ((IParameterisedWorkflowNode)node).BindParameters(JsonSerializer.Serialize(parameters));
        return node;
    }

    private sealed class FakeGroupSource : ILoudnessGroupSource
    {
        private readonly int? _eligibleTotal;
        private readonly LoudnessAnalysisGroup[] _groups;

        public FakeGroupSource(SourceId sourceId, params LoudnessAnalysisGroup[] groups)
        {
            SourceId = sourceId;
            _groups = groups;
        }

        // Reports a larger eligible total than the groups hold — the whole collection, done tracks included.
        public FakeGroupSource(SourceId sourceId, int eligibleTotal, params LoudnessAnalysisGroup[] groups)
        {
            SourceId = sourceId;
            _eligibleTotal = eligibleTotal;
            _groups = groups;
        }

        public LoudnessAnalysisScope? RequestedScope { get; private set; }

        public SourceId SourceId { get; }

        public Task<LoudnessGroupSet> BuildGroupsAsync(
            ImmutableArray<MediaPoolId> pools, CancellationToken cancellationToken)
            => Task.FromResult(LoudnessGroupSet.Empty);

        public Task<LoudnessGroupSet> BuildScopeGroupsAsync(
            LoudnessAnalysisScope scope, CancellationToken cancellationToken)
        {
            RequestedScope = scope;
            var eligible = _eligibleTotal ?? _groups.Sum(g => g.Tracks.Length);
            return Task.FromResult(new LoudnessGroupSet([.. _groups], eligible));
        }
    }

    private sealed class FakeAnalyser(LoudnessMeasurement measurement) : ILoudnessAnalyser
    {
        public Task<LoudnessMeasurement?> AnalyseFileAsync(string filePath, CancellationToken cancellationToken)
            => Task.FromResult<LoudnessMeasurement?>(measurement);

        public Task<LoudnessMeasurement?> AnalysePcmAsync(PcmStream stream, CancellationToken cancellationToken)
            => Task.FromResult<LoudnessMeasurement?>(measurement);
    }

    // Thread-safe for the same reason as the pool node's store fake: groups are measured in parallel.
    private sealed class FakeStore : ILoudnessService
    {
        public ConcurrentDictionary<(SourceId, TrackId), Loudness> Stored { get; } = new();

        public Loudness? GetLoudness(SourceId sourceId, TrackId trackId)
            => Stored.GetValueOrDefault((sourceId, trackId));

        public LoudnessState GetState(SourceId sourceId, TrackId trackId)
            => Stored.ContainsKey((sourceId, trackId)) ? LoudnessState.Analysed : LoudnessState.Unanalysed;

        public Task SetLoudnessAsync(SourceId sourceId, TrackId trackId, Loudness loudness)
        {
            Stored[(sourceId, trackId)] = loudness;
            return Task.CompletedTask;
        }

        public Task SetFailedAsync(SourceId sourceId, TrackId trackId) => Task.CompletedTask;

        public Task LoadAsync() => Task.CompletedTask;
    }

    private sealed class NoopContext : IWorkflowNodeContext
    {
        public WorkflowId WorkflowId => default;

        public void ReportProgress(WorkflowNodeProgress progress)
        {
        }
    }

    private sealed class IdentifiedContext : IWorkflowNodeContext
    {
        public WorkflowId WorkflowId { get; } = WorkflowId.Generate();

        public void ReportProgress(WorkflowNodeProgress progress)
        {
        }
    }

    private sealed class CapturingContext : IWorkflowNodeContext
    {
        public List<WorkflowNodeProgress> Reports { get; } = [];

        public WorkflowId WorkflowId => default;

        public void ReportProgress(WorkflowNodeProgress progress) => Reports.Add(progress);
    }
}