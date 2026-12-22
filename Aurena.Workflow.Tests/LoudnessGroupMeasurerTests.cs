// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Concurrent;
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

// The shared loudness-group measurer behind both loudness nodes. It measures each track via a (faked) analyser,
// computes the group's shared album gain, and sinks the result — recording undecodable files as Failed and
// writing a group only once it's fully measured, and announcing labelled groups for the Scan tab's found list.
public sealed class LoudnessGroupMeasurerTests
{
    private static readonly SourceId Source = (SourceId)new Guid("4acbfecd-1114-4813-afeb-220fc1ab263f");

    private static LoudnessMeasurement Measure(double gain, double peak)
        => new(gain, peak, -18.0 - gain, -18.0);

    private static LoudnessAnalysisTrack Track(TrackId id, string path, double seconds)
        => new(id, path, TimeSpan.FromSeconds(seconds));

    [Fact]
    public async Task MeasureAsync_announces_each_track_as_it_is_measured_ahead_of_the_groups_commit()
    {
        // A group commits as a unit (album gain needs every track), so the store — and the value-carrying
        // TrackLoudnessChangedEvent — say nothing until the whole album is done. Without this per-track
        // signal an open track list stays entirely unlit for the length of the run.
        var first = TrackId.Generate();
        var second = TrackId.Generate();
        var analyser = new FakeAnalyser
        {
            ["/1.flac"] = Measure(-6.0, 0.9),
            ["/2.flac"] = Measure(-4.0, 0.8)
        };
        var bus = new CapturingBus();
        var measurer = new LoudnessGroupMeasurer(
            analyser, new FakeLoudnessService(), [], bus, new MediaScanSettings(),
            NullLogger<LoudnessGroupMeasurer>.Instance);

        await measurer.MeasureAsync(
            [
                new LoudnessAnalysisGroup(Source,
                    [Track(first, "/1.flac", 200), Track(second, "/2.flac", 200)])
            ],
            new NoopContext(), CancellationToken.None);

        var measured = bus.PublishedOf<TrackLoudnessMeasuredEvent>().ToList();
        Assert.Equal(2, measured.Count);
        Assert.All(measured, m => Assert.Equal(Source, m.SourceId));
        Assert.Equal([first, second], measured.Select(m => m.TrackId));
    }

    [Fact]
    public async Task MeasureAsync_announces_no_measurement_for_a_track_that_would_not_decode()
    {
        // A failed track is recorded Failed and stays unlit — lighting it would claim work that produced
        // nothing.
        var good = TrackId.Generate();
        var bad = TrackId.Generate();
        var analyser = new FakeAnalyser
        {
            ["/good.flac"] = Measure(-6.0, 0.9)
        };
        var bus = new CapturingBus();
        var measurer = new LoudnessGroupMeasurer(
            analyser, new FakeLoudnessService(), [], bus, new MediaScanSettings(),
            NullLogger<LoudnessGroupMeasurer>.Instance);

        await measurer.MeasureAsync(
            [
                new LoudnessAnalysisGroup(Source,
                    [Track(good, "/good.flac", 200), Track(bad, "/bad.flac", 200)])
            ],
            new NoopContext(), CancellationToken.None);

        var measured = Assert.Single(bus.PublishedOf<TrackLoudnessMeasuredEvent>());
        Assert.Equal(good, measured.TrackId);
    }

    [Fact]
    public async Task MeasureAsync_announces_a_labelled_group_it_analysed_for_the_scan_found_list()
    {
        var t = TrackId.Generate();
        var pool = MediaPoolId.Generate();
        var label = new LoudnessGroupLabel(pool, "Albums", "Abbey Road", "The Beatles", "Beatles/Abbey Road");
        var analyser = new FakeAnalyser
        {
            ["/a.flac"] = Measure(-6.0, 0.9)
        };
        var store = new FakeLoudnessService();
        var bus = new CapturingBus();
        var measurer = new LoudnessGroupMeasurer(
            analyser, store, [], bus, new MediaScanSettings(), NullLogger<LoudnessGroupMeasurer>.Instance);

        await measurer.MeasureAsync(
            [new LoudnessAnalysisGroup(Source, [Track(t, "/a.flac", 200)], label)],
            new NoopContext(), CancellationToken.None);

        var analysed = Assert.Single(bus.PublishedOf<LoudnessGroupAnalysedEvent>());
        Assert.Equal(pool, analysed.PoolId);
        Assert.Equal("Albums", analysed.Source);
        Assert.Equal("Abbey Road", analysed.Name);
        Assert.Equal("Beatles/Abbey Road", analysed.RelativePath);
        Assert.Equal(1, analysed.TrackCount);
    }

    [Fact]
    public async Task MeasureAsync_counts_only_the_tracks_that_measured_on_the_analysed_announcement()
    {
        // The Scan tab tallies analysed *tracks* from this count, so a group that commits with one of its
        // tracks unmeasurable must report the one that measured — not the group's size.
        var pool = MediaPoolId.Generate();
        var label = new LoudnessGroupLabel(pool, "Albums", "Abbey Road", "The Beatles", "Beatles/Abbey Road");
        var analyser = new FakeAnalyser
        {
            ["/a.flac"] = Measure(-6.0, 0.9)
        }; // "/bad.flac" absent → null → failed
        var store = new FakeLoudnessService();
        var bus = new CapturingBus();
        var measurer = new LoudnessGroupMeasurer(
            analyser, store, [], bus, new MediaScanSettings(), NullLogger<LoudnessGroupMeasurer>.Instance);

        await measurer.MeasureAsync(
        [
            new LoudnessAnalysisGroup(
                Source,
                [Track(TrackId.Generate(), "/a.flac", 200), Track(TrackId.Generate(), "/bad.flac", 200)],
                label)
        ], new NoopContext(), CancellationToken.None);

        Assert.Equal(1, Assert.Single(bus.PublishedOf<LoudnessGroupAnalysedEvent>()).TrackCount);
    }

    [Fact]
    public async Task MeasureAsync_announces_nothing_for_a_group_with_no_label_or_no_measured_track()
    {
        var labelled = TrackId.Generate();
        var pool = MediaPoolId.Generate();
        var label = new LoudnessGroupLabel(pool, "Retro Collections", "Cybernoid.sid", "3 subsongs", "Cybernoid.sid");
        var analyser = new FakeAnalyser
        {
            ["/ok.flac"] = Measure(-6.0, 0.9)
        }; // "/bad" absent → null → failed
        var store = new FakeLoudnessService();
        var bus = new CapturingBus();
        var measurer = new LoudnessGroupMeasurer(
            analyser, store, [], bus, new MediaScanSettings(), NullLogger<LoudnessGroupMeasurer>.Instance);

        await measurer.MeasureAsync(
        [
            // Analysed, but no label → no found row.
            new LoudnessAnalysisGroup(Source, [Track(TrackId.Generate(), "/ok.flac", 100)]),
            // Labelled, but every track fails to decode → nothing measured → no found row.
            new LoudnessAnalysisGroup(Source, [Track(labelled, "/bad.flac", 100)], label)
        ], new NoopContext(), CancellationToken.None);

        Assert.Empty(bus.PublishedOf<LoudnessGroupAnalysedEvent>());
    }

    [Fact]
    public async Task MeasureAsync_reports_the_resume_baseline_first_so_the_percent_shows_immediately()
    {
        // A resume: 60 of the pool's 100 tracks were measured on a prior run; this run does the remaining group.
        var t = TrackId.Generate();
        var analyser = new FakeAnalyser
        {
            ["/a.flac"] = Measure(-6.0, 0.9)
        };
        var store = new FakeLoudnessService();
        var context = new CapturingContext();
        var measurer = new LoudnessGroupMeasurer(
            analyser, store, [], new CapturingBus(), new MediaScanSettings(), NullLogger<LoudnessGroupMeasurer>.Instance);

        await measurer.MeasureAsync(
            [new LoudnessAnalysisGroup(Source, [Track(t, "/a.flac", 200)])],
            context, CancellationToken.None, 60, 100);

        // The very first progress reported is the already-done baseline (60/100), so the footer reads "(60%)"
        // the instant the work-set is known, rather than a number-less "Resuming analysis…" until a track lands.
        Assert.Equal(60, context.Reports[0].CompletedItems);
        Assert.Equal(100, context.Reports[0].TotalItems);
    }

    [Fact]
    public async Task MeasureAsync_announces_a_labelled_group_started_when_measurement_begins()
    {
        var t = TrackId.Generate();
        var pool = MediaPoolId.Generate();
        var label = new LoudnessGroupLabel(pool, "Albums", "Abbey Road", "The Beatles", "Beatles/Abbey Road");
        var analyser = new FakeAnalyser
        {
            ["/a.flac"] = Measure(-6.0, 0.9)
        };
        var store = new FakeLoudnessService();
        var bus = new CapturingBus();
        var measurer = new LoudnessGroupMeasurer(
            analyser, store, [], bus, new MediaScanSettings(), NullLogger<LoudnessGroupMeasurer>.Instance);

        await measurer.MeasureAsync(
            [new LoudnessAnalysisGroup(Source, [Track(t, "/a.flac", 200)], label)],
            new NoopContext(), CancellationToken.None);

        // The pool is announced as started so the Scan tab can breathe it while the group is measured.
        var started = Assert.Single(bus.PublishedOf<LoudnessGroupStartedEvent>());
        Assert.Equal(pool, started.PoolId);
    }

    [Fact]
    public async Task MeasureAsync_announces_no_started_for_an_unlabelled_group()
    {
        var analyser = new FakeAnalyser
        {
            ["/a.flac"] = Measure(-6.0, 0.9)
        };
        var store = new FakeLoudnessService();
        var bus = new CapturingBus();
        var measurer = new LoudnessGroupMeasurer(
            analyser, store, [], bus, new MediaScanSettings(), NullLogger<LoudnessGroupMeasurer>.Instance);

        // No label → no pool to breathe → no started event (the same rule the analysed/failed rows follow).
        await measurer.MeasureAsync(
            [new LoudnessAnalysisGroup(Source, [Track(TrackId.Generate(), "/a.flac", 200)])],
            new NoopContext(), CancellationToken.None);

        Assert.Empty(bus.PublishedOf<LoudnessGroupStartedEvent>());
    }

    [Fact]
    public async Task MeasureAsync_announces_a_labelled_group_that_fully_failed_as_a_failed_row_with_a_reason()
    {
        var bad = TrackId.Generate();
        var pool = MediaPoolId.Generate();
        var label = new LoudnessGroupLabel(pool, "Retro Collections", "Ping_Pong.sid", "18 subsongs", "Ping_Pong.sid");
        // The provider refuses to render the tune (no known length) — every track in the group fails, so the
        // group measures nothing and must surface as a red Failed row carrying the refusal reason.
        var analyser = new FakeAnalyser
        {
            PcmMeasurement = Measure(-3.0, 0.7)
        };
        var store = new FakeLoudnessService();
        var bus = new CapturingBus();
        var provider = new FakeDecodableSource(
            Source, _ => throw new InvalidOperationException("'Ping_Pong.sid' has no known length to render."));
        var measurer = new LoudnessGroupMeasurer(
            analyser, store, [provider], bus, new MediaScanSettings(), NullLogger<LoudnessGroupMeasurer>.Instance);

        await measurer.MeasureAsync(
            [new LoudnessAnalysisGroup(Source, [Track(bad, "Ping_Pong.sid", 0)], label)],
            new NoopContext(), CancellationToken.None);

        Assert.Empty(bus.PublishedOf<LoudnessGroupAnalysedEvent>());
        var failed = Assert.Single(bus.PublishedOf<LoudnessGroupFailedEvent>());
        Assert.Equal(pool, failed.PoolId);
        Assert.Equal("Ping_Pong.sid", failed.Name);
        Assert.Equal("'Ping_Pong.sid' has no known length to render.", failed.Reason);
        Assert.Equal("Ping_Pong.sid", failed.RelativePath);
    }

    private static LoudnessGroupMeasurer Measurer(
        FakeAnalyser analyser, FakeLoudnessService store, IEnumerable<IDecodableSourceProvider> providers)
        => new(analyser, store, providers, new CapturingBus(), new MediaScanSettings(), NullLogger<LoudnessGroupMeasurer>.Instance);

    [Fact]
    public async Task MeasureAsync_stores_every_track_with_the_shared_album_gain()
    {
        // Arrange — two tracks, one loud one quiet, measured by the analyser.
        var a = TrackId.Generate();
        var b = TrackId.Generate();
        var analyser = new FakeAnalyser
        {
            ["/a.flac"] = Measure(-6.0, 0.9),
            ["/b.flac"] = Measure(6.0, 0.5)
        };
        var store = new FakeLoudnessService();
        var measurer = Measurer(analyser, store, []);

        // Act
        await measurer.MeasureAsync(
            [new LoudnessAnalysisGroup(Source, [Track(a, "/a.flac", 200), Track(b, "/b.flac", 200)])],
            new NoopContext(), CancellationToken.None);

        // Assert
        Assert.Empty(store.Failed);
        var expectedAlbumGain = AlbumLoudness.CombineGainDb([(-6.0, TimeSpan.FromSeconds(200)), (6.0, TimeSpan.FromSeconds(200))]);

        var trackA = store.Stored[(Source, a)];
        var trackB = store.Stored[(Source, b)];
        // Each row keeps its own track gain/peak but shares the album gain and album peak (max = 0.9).
        Assert.Equal(-6.0, trackA.TrackGainDb);
        Assert.Equal(6.0, trackB.TrackGainDb);
        Assert.Equal(expectedAlbumGain, trackA.AlbumGainDb, 6);
        Assert.Equal(expectedAlbumGain, trackB.AlbumGainDb, 6);
        Assert.Equal(0.9, trackA.AlbumPeak);
        Assert.Equal(0.9, trackB.AlbumPeak);
    }

    [Fact]
    public async Task MeasureAsync_marks_an_undecodable_track_failed_and_still_stores_the_rest()
    {
        // Arrange — the analyser can't decode /bad.flac (returns null).
        var good = TrackId.Generate();
        var bad = TrackId.Generate();
        var analyser = new FakeAnalyser
        {
            ["/good.flac"] = Measure(-4.0, 0.8)
        }; // /bad.flac absent → null
        var store = new FakeLoudnessService();
        var measurer = Measurer(analyser, store, []);

        // Act
        await measurer.MeasureAsync(
            [new LoudnessAnalysisGroup(Source, [Track(good, "/good.flac", 180), Track(bad, "/bad.flac", 180)])],
            new NoopContext(), CancellationToken.None);

        // Assert
        Assert.Contains((Source, bad), store.Failed);
        Assert.True(store.Stored.ContainsKey((Source, good)));
        Assert.False(store.Stored.ContainsKey((Source, bad)));
        // Album gain is over the one measured track, so it equals that track's gain.
        Assert.Equal(-4.0, store.Stored[(Source, good)].AlbumGainDb, 6);
    }

    [Fact]
    public async Task MeasureAsync_writes_nothing_when_cancelled()
    {
        var analyser = new FakeAnalyser
        {
            ["/a.flac"] = Measure(-6.0, 0.9)
        };
        var store = new FakeLoudnessService();
        var measurer = Measurer(analyser, store, []);

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => measurer.MeasureAsync(
                [new LoudnessAnalysisGroup(Source, [Track(TrackId.Generate(), "/a.flac", 200)])],
                new NoopContext(), cts.Token));
        Assert.Empty(store.Stored);
        Assert.Empty(store.Failed);
    }

    [Fact]
    public async Task MeasureAsync_computes_each_group_album_gain_independently()
    {
        var g1t = TrackId.Generate();
        var g2t = TrackId.Generate();
        var source2 = (SourceId)new Guid("f347d0d8-7034-46fd-ac2d-4ffb6018df56");
        var analyser = new FakeAnalyser
        {
            ["/g1.flac"] = Measure(-8.0, 0.7),
            ["/g2.flac"] = Measure(-2.0, 0.6)
        };
        var store = new FakeLoudnessService();
        var measurer = Measurer(analyser, store, []);

        await measurer.MeasureAsync(
        [
            new LoudnessAnalysisGroup(Source, [Track(g1t, "/g1.flac", 100)]),
            new LoudnessAnalysisGroup(source2, [Track(g2t, "/g2.flac", 100)])
        ], new NoopContext(), CancellationToken.None);

        // A single-track group's album gain is that track's gain — proving groups don't bleed into each other.
        Assert.Equal(-8.0, store.Stored[(Source, g1t)].AlbumGainDb, 6);
        Assert.Equal(-2.0, store.Stored[(source2, g2t)].AlbumGainDb, 6);
    }

    [Fact]
    public async Task MeasureAsync_measures_a_provider_backed_source_from_pcm()
    {
        // Arrange — the source has a decodable-source provider (retro), so the measurer must synthesise PCM. The
        // file path is unknown to the file analyser, so a wrong file-decode would fail instead of storing.
        var t = TrackId.Generate();
        var analyser = new FakeAnalyser
        {
            PcmMeasurement = Measure(-3.0, 0.7)
        };
        var store = new FakeLoudnessService();
        var provider = new FakeDecodableSource(Source, _ => new PcmStream(44100, 2, new MemoryStream()));
        var measurer = Measurer(analyser, store, [provider]);

        // Act
        await measurer.MeasureAsync(
            [new LoudnessAnalysisGroup(Source, [Track(t, "tune.sid", 120)])],
            new NoopContext(), CancellationToken.None);

        // Assert — the PCM measurement was stored (proving the file path was not decoded), stamped DeepAnalysis.
        Assert.Empty(store.Failed);
        Assert.Equal(-3.0, store.Stored[(Source, t)].TrackGainDb);
        Assert.Equal(LoudnessOrigin.DeepAnalysis, store.Stored[(Source, t)].Origin);
    }

    [Fact]
    public async Task MeasureAsync_marks_a_source_that_cannot_render_failed()
    {
        // Arrange — the provider refuses to render (e.g. a tune with no known length), throwing.
        var t = TrackId.Generate();
        var analyser = new FakeAnalyser
        {
            PcmMeasurement = Measure(-3.0, 0.7)
        };
        var store = new FakeLoudnessService();
        var provider = new FakeDecodableSource(
            Source, _ => throw new InvalidOperationException("no known length to render"));
        var measurer = Measurer(analyser, store, [provider]);

        // Act
        await measurer.MeasureAsync(
            [new LoudnessAnalysisGroup(Source, [Track(t, "tune.sid", 0)])],
            new NoopContext(), CancellationToken.None);

        // Assert — an un-renderable tune is recorded Failed (a resume skips it), not a workflow fault.
        Assert.Contains((Source, t), store.Failed);
        Assert.False(store.Stored.ContainsKey((Source, t)));
    }

    private sealed class FakeAnalyser : Dictionary<string, LoudnessMeasurement>, ILoudnessAnalyser
    {
        // The measurement returned for any PCM stream (a provider-backed source is measured through this path,
        // never by file). Null keeps the PCM path un-analysable, mirroring an absent file entry.
        public LoudnessMeasurement? PcmMeasurement { get; init; }

        public Task<LoudnessMeasurement?> AnalyseFileAsync(string filePath, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(TryGetValue(filePath, out var m) ? m : null);
        }

        public Task<LoudnessMeasurement?> AnalysePcmAsync(PcmStream stream, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(PcmMeasurement);
        }
    }

    // A decodable-source provider for one source. The node keys on its SourceId to choose the PCM path; open
    // yields the stream (or throws, for a tune that can't be rendered).
    private sealed class FakeDecodableSource(SourceId sourceId, Func<string, PcmStream> open)
        : IDecodableSourceProvider
    {
        public SourceId SourceId => sourceId;

        public Task<PcmStream> OpenPcmStreamAsync(string trackId, CancellationToken cancellationToken)
            => Task.FromResult(open(trackId));
    }

    // The real ILoudnessService serialises its own writes (WriteGatedCache), which is what makes measuring
    // groups in parallel safe — so the fake is thread-safe too (a plain Dictionary races under the node's
    // Parallel.ForEachAsync over groups and can drop or corrupt an entry).
    private sealed class FakeLoudnessService : ILoudnessService
    {
        public ConcurrentDictionary<(SourceId, TrackId), Loudness> Stored { get; } = new();
        public ConcurrentBag<(SourceId, TrackId)> Failed { get; } = [];

        public Loudness? GetLoudness(SourceId sourceId, TrackId trackId)
            => Stored.GetValueOrDefault((sourceId, trackId));

        public LoudnessState GetState(SourceId sourceId, TrackId trackId)
            => Stored.ContainsKey((sourceId, trackId)) ? LoudnessState.Analysed
                : Failed.Contains((sourceId, trackId)) ? LoudnessState.Failed
                : LoudnessState.Unanalysed;

        public Task SetLoudnessAsync(SourceId sourceId, TrackId trackId, Loudness loudness)
        {
            Stored[(sourceId, trackId)] = loudness;
            return Task.CompletedTask;
        }

        public Task SetFailedAsync(SourceId sourceId, TrackId trackId)
        {
            Failed.Add((sourceId, trackId));
            return Task.CompletedTask;
        }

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
        public WorkflowId WorkflowId => default;

        public void ReportProgress(WorkflowNodeProgress progress) => Reports.Add(progress);
    }
}