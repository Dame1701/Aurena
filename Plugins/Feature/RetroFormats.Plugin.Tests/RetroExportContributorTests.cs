// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using NSubstitute;
using RetroFormats.Plugin.Library;
using RetroFormats.Plugin.Workflow;

namespace RetroFormats.Plugin.Tests;

// Retro's half of a collection export (docs/workflow-engine-plan.md §12.7, R4). The two properties that matter
// are the ones no other collection has: a subsong (one .sid backs several rows, so the render is per-row and
// the copy path is impossible), and the zero-duration refusal (an unknown length would render silently wrong).
public sealed class RetroExportContributorTests
{
    private static readonly string Scratch = Path.Combine(Path.GetTempPath(), "scratch");
    private readonly RetroExportContributor _contributor;

    private readonly IMediaPoolService _pools = Substitute.For<IMediaPoolService>();

    public RetroExportContributorTests()
    {
        // Resolve each track to a distinct absolute path so the render request points at a real source.
        _pools.ResolvePath(Arg.Any<ITrack>()).Returns(call => "/library/" + call.Arg<ITrack>().FilePath);
        _contributor = new RetroExportContributor(_pools);
    }

    [Fact]
    public void CanContribute_ClaimsARetroCollection()
    {
        Assert.True(_contributor.CanContribute(new RetroTrackCollection()));
    }

    // Exactly one contributor should claim a collection; retro must not claim an album/playlist/podcast, or it
    // would try to render files GStreamer can already decode.
    [Fact]
    public void CanContribute_LeavesEveryOtherCollectionAlone()
    {
        Assert.False(_contributor.CanContribute(new TrackCollection()));
    }

    [Fact]
    public void Prepare_ContributesASingleRetroRenderNode()
    {
        var contribution = _contributor.Prepare([Tune("a.sid", 0)], Scratch);

        var node = Assert.Single(contribution.ProducerNodes);
        Assert.Equal(RetroRenderNode.LogicalName, node.LogicalName);
    }

    // The whole reason retro needs its own node: one .sid backs several subsong rows, so the render is per-row.
    // A source→destination copy could not tell them apart; here each row renders to its own WAV.
    [Fact]
    public void Prepare_RendersEachSubsongOfASharedFileSeparately()
    {
        var contribution = _contributor.Prepare(
            [Tune("tune.sid", 0), Tune("tune.sid", 1)], Scratch);

        var items = ((RetroRenderNodeParameters)contribution.ProducerNodes[0].Parameters).Items;
        Assert.Equal(2, items.Length);
        Assert.All(items, i => Assert.Equal("/library/tune.sid", i.SourcePath));
        Assert.Equal([0, 1], items.Select(i => i.SubsongIndex));
        Assert.NotEqual(items[0].DestinationWavPath, items[1].DestinationWavPath);
    }

    // The scratch WAVs are named by position, and those same paths are what the encode node reads — the render
    // writes each destination, the encode consumes it, and there is no blackboard between them.
    [Fact]
    public void Prepare_NamesScratchByPosition_AndHandsThoseSamePathsToTheEncode()
    {
        var contribution = _contributor.Prepare([Tune("a.sid", 0), Tune("b.sid", 0)], Scratch);

        var items = ((RetroRenderNodeParameters)contribution.ProducerNodes[0].Parameters).Items;
        Assert.Equal(items.Select(i => i.DestinationWavPath), contribution.SourcePaths);
        Assert.All(contribution.SourcePaths, p => Assert.Equal(Scratch, Path.GetDirectoryName(p)));
        Assert.NotEqual(contribution.SourcePaths[0], contribution.SourcePaths[1]);
    }

    // A zero duration is not "short" — it means the length was never established (an unconfigured HVSC
    // song-lengths path, or an AY with no length in its header). Rendering an arbitrary length is silently
    // wrong, so the export is refused and the count named for the user to fix.
    [Fact]
    public void DescribeExportBlock_RefusesWhenAnyTuneHasNoKnownLength()
    {
        var block = _contributor.DescribeExportBlock(
            [Tune("a.sid", 0, 90), Tune("b.sid", 0, 0)]);

        Assert.NotNull(block);
        Assert.Contains("1 tune", block);
    }

    [Fact]
    public void DescribeExportBlock_AllowsWhenEveryTuneHasALength()
    {
        Assert.Null(_contributor.DescribeExportBlock([Tune("a.sid", 0, 90), Tune("b.sid", 1)]));
    }

    private static ITrack Tune(string filePath, int subsong, int seconds = 120) =>
        new FakeRetroTrack(filePath, subsong, TimeSpan.FromSeconds(seconds));

    private sealed record FakeRetroTrack(string FilePath, int SubsongIndex, TimeSpan Duration) : ITrack
    {
        public TrackId Id { get; } = TrackId.Generate();
        public SourceId SourceId => default;
        public string Name => Path.GetFileNameWithoutExtension(FilePath);
        public int Index => 1;
        public int DiscNumber => 1;
    }
}