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
using Aurena.Core.Models;
using Aurena.Core.Streaming;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using Aurena.Workflow.Execution;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aurena.Workflow.Tests;

// The pool-scoped loudness node gathers its groups from the registered ILoudnessGroupSources at run time
// (passing the pools it was given), then measures them all through the shared measurer. It names no domain
// concept — the sources decide what the groups are.
public sealed class PoolLoudnessAnalysisNodeTests
{
    private static readonly SourceId AlbumSource = (SourceId)new Guid("4acbfecd-1114-4813-afeb-220fc1ab263f");
    private static readonly SourceId RetroSource = (SourceId)new Guid("f347d0d8-7034-46fd-ac2d-4ffb6018df56");

    [Fact]
    public async Task StartAsync_measures_the_groups_from_every_source_for_its_pools()
    {
        // Arrange — two sources (an album-like and a retro-like), each contributing one group. The analyser
        // measures any file; the retro source's tracks are covered by a provider so they go via PCM.
        var pools = new[]
        {
            MediaPoolId.Generate(),
            MediaPoolId.Generate()
        }.ToImmutableArray();
        var albumTrack = TrackId.Generate();
        var retroTrack = TrackId.Generate();

        var analyser = new FakeAnalyser(new LoudnessMeasurement(-5.0, 0.8, -13.0, -18.0));
        var store = new FakeStore();
        var provider = new FakeProvider(RetroSource);
        var measurer = new LoudnessGroupMeasurer(
            analyser, store, [provider], new CapturingBus(), new MediaScanSettings(), NullLogger<LoudnessGroupMeasurer>.Instance);

        var albumSource = new FakeGroupSource(new LoudnessAnalysisGroup(
            AlbumSource, [new LoudnessAnalysisTrack(albumTrack, "/album/a.flac", TimeSpan.FromSeconds(180))]));
        var retroSource = new FakeGroupSource(new LoudnessAnalysisGroup(
            RetroSource, [new LoudnessAnalysisTrack(retroTrack, "tune.sid", TimeSpan.FromSeconds(90))]));

        var node = new PoolLoudnessAnalysisNode(measurer, [albumSource, retroSource]);
        ((IParameterisedWorkflowNode)node).BindParameters(
            JsonSerializer.Serialize(new PoolLoudnessAnalysisNodeParameters(pools)));

        // Act
        var outcome = await node.StartAsync(new NoopContext(), CancellationToken.None);

        // Assert — every source's group was measured and stored, and each source was asked for the node's pools.
        Assert.Equal(WorkflowOutcome.Succeeded, outcome);
        Assert.True(store.Stored.ContainsKey((AlbumSource, albumTrack)));
        Assert.True(store.Stored.ContainsKey((RetroSource, retroTrack)));
        // Element-wise: the pools round-trip through the node's serialised params, so they are a different
        // ImmutableArray instance (whose reference-based equality would fail a direct Assert.Equal).
        Assert.Equal(pools.ToArray(), albumSource.RequestedPools.ToArray());
        Assert.Equal(pools.ToArray(), retroSource.RequestedPools.ToArray());
        Assert.Equal(LoudnessOrigin.DeepAnalysis, store.Stored[(AlbumSource, albumTrack)].Origin);
    }

    [Fact]
    public async Task StartAsync_reports_progress_against_the_whole_pool_counting_already_done_tracks()
    {
        // The pool holds 10 analysable tracks; 7 were analysed on a prior run, so only a 3-track group remains.
        var t1 = TrackId.Generate();
        var t2 = TrackId.Generate();
        var t3 = TrackId.Generate();
        var analyser = new FakeAnalyser(new LoudnessMeasurement(-5.0, 0.8, -13.0, -18.0));
        var store = new FakeStore();
        var measurer = new LoudnessGroupMeasurer(
            analyser, store, [], new CapturingBus(), new MediaScanSettings(), NullLogger<LoudnessGroupMeasurer>.Instance);
        var remaining = new LoudnessAnalysisGroup(AlbumSource,
        [
            new LoudnessAnalysisTrack(t1, "/1.flac", TimeSpan.FromSeconds(100)),
            new LoudnessAnalysisTrack(t2, "/2.flac", TimeSpan.FromSeconds(100)),
            new LoudnessAnalysisTrack(t3, "/3.flac", TimeSpan.FromSeconds(100))
        ]);
        var source = new FakeGroupSource(10, remaining);

        var node = new PoolLoudnessAnalysisNode(measurer, [source]);
        ((IParameterisedWorkflowNode)node).BindParameters(
            JsonSerializer.Serialize(new PoolLoudnessAnalysisNodeParameters([MediaPoolId.Generate()])));

        var context = new CapturingContext();
        await node.StartAsync(context, CancellationToken.None);

        // Total is the whole pool (10); the count runs from the 7 already done up to 10 — an accurate
        // whole-pool percentage rather than 1..3 over just the remainder. The 7-done baseline is reported up
        // front (before any track of this run is measured) so the resume percentage shows immediately.
        Assert.All(context.Reports, r => Assert.Equal(10, r.TotalItems));
        Assert.Equal([7, 8, 9, 10], context.Reports.Select(r => r.CompletedItems));
        Assert.Equal(10, context.Last.CompletedItems);
    }

    [Fact]
    public async Task StartAsync_succeeds_and_writes_nothing_when_no_source_has_groups()
    {
        var analyser = new FakeAnalyser(new LoudnessMeasurement(-5.0, 0.8, -13.0, -18.0));
        var store = new FakeStore();
        var measurer = new LoudnessGroupMeasurer(
            analyser, store, [], new CapturingBus(), new MediaScanSettings(), NullLogger<LoudnessGroupMeasurer>.Instance);
        var emptySource = new FakeGroupSource(); // yields no groups

        var node = new PoolLoudnessAnalysisNode(measurer, [emptySource]);
        ((IParameterisedWorkflowNode)node).BindParameters(
            JsonSerializer.Serialize(new PoolLoudnessAnalysisNodeParameters([MediaPoolId.Generate()])));

        var outcome = await node.StartAsync(new NoopContext(), CancellationToken.None);

        Assert.Equal(WorkflowOutcome.Succeeded, outcome);
        Assert.Empty(store.Stored);
    }

    private sealed class FakeGroupSource : ILoudnessGroupSource
    {
        private readonly int? _eligibleTotal;
        private readonly LoudnessAnalysisGroup[] _groups;

        public FakeGroupSource(params LoudnessAnalysisGroup[] groups)
        {
            _groups = groups;
        }

        // Reports a larger eligible total than the groups hold — a pool with tracks already analysed on a
        // prior run, so the node counts them from the start.
        public FakeGroupSource(int eligibleTotal, params LoudnessAnalysisGroup[] groups)
        {
            _eligibleTotal = eligibleTotal;
            _groups = groups;
        }

        public ImmutableArray<MediaPoolId> RequestedPools { get; private set; }

        public SourceId SourceId => AlbumSource;

        public Task<LoudnessGroupSet> BuildGroupsAsync(
            ImmutableArray<MediaPoolId> pools, CancellationToken cancellationToken)
        {
            RequestedPools = pools;
            var eligible = _eligibleTotal ?? _groups.Sum(g => g.Tracks.Length);
            return Task.FromResult(new LoudnessGroupSet([.. _groups], eligible));
        }

        // The pool node never asks for a scope; the scope-scoped node has its own tests.
        public Task<LoudnessGroupSet> BuildScopeGroupsAsync(
            LoudnessAnalysisScope scope, CancellationToken cancellationToken)
            => Task.FromResult(LoudnessGroupSet.Empty);
    }

    private sealed class FakeAnalyser(LoudnessMeasurement measurement) : ILoudnessAnalyser
    {
        public Task<LoudnessMeasurement?> AnalyseFileAsync(string filePath, CancellationToken cancellationToken)
            => Task.FromResult<LoudnessMeasurement?>(measurement);

        public Task<LoudnessMeasurement?> AnalysePcmAsync(PcmStream stream, CancellationToken cancellationToken)
            => Task.FromResult<LoudnessMeasurement?>(measurement);
    }

    private sealed class FakeProvider(SourceId sourceId) : IDecodableSourceProvider
    {
        public SourceId SourceId => sourceId;

        public Task<PcmStream> OpenPcmStreamAsync(string trackId, CancellationToken cancellationToken)
            => Task.FromResult(new PcmStream(44100, 2, new MemoryStream()));
    }

    // The real ILoudnessService serialises its own writes (WriteGatedCache), which is what makes measuring
    // groups in parallel safe — so the fake is thread-safe too (a plain Dictionary races under the node's
    // Parallel.ForEachAsync over groups and can drop or corrupt an entry). Matches FakeLoudnessService in
    // AnalyseLoudnessNodeTests, which hit the same race.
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

    private sealed class CapturingContext : IWorkflowNodeContext
    {
        public List<WorkflowNodeProgress> Reports { get; } = [];
        public WorkflowNodeProgress Last => Reports[^1];

        public WorkflowId WorkflowId => default;

        public void ReportProgress(WorkflowNodeProgress progress) => Reports.Add(progress);
    }
}