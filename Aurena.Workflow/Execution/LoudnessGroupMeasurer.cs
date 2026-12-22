// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.Streaming;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.Logging;

namespace Aurena.Workflow.Execution;

/// <summary>
///     The shared measurement engine behind both loudness nodes: given the groups to analyse, it measures every
///     track and sinks the result to <see cref="ILoudnessService" />. It names no domain concept — a group is
///     just a set of tracks that share an album gain; who chose them (submit-time parameters, or a runtime
///     <see cref="ILoudnessGroupSource" /> over some pools) is the node's business, not this.
///     <para>
///         <b>A group is analysed as a unit.</b> Album gain needs every track in the group, so it measures them
///         all first and writes nothing until the group is complete — a cancel mid-group therefore leaves no
///         partial rows, and a resume re-does the whole group (the album-level resume unit). A track that won't
///         decode/produce audio is recorded <see cref="ILoudnessService.SetFailedAsync">Failed</see> so a resume
///         skips it rather than re-hammering it forever; the rest of the group still completes.
///     </para>
///     <para>
///         <b>File or synthesised PCM — decided by the source, not the domain.</b> A group whose
///         <see cref="LoudnessAnalysisGroup.SourceId" /> has a registered <see cref="IDecodableSourceProvider" />
///         (a source GStreamer can't decode from a file — a retro tune synthesised in-process) is measured from
///         the PCM that provider yields; every other group is measured from its file. It consults the same
///         domain-agnostic seam the streaming path uses, keyed on the source id the group carries.
///     </para>
///     <para>
///         <b>Groups are analysed several at a time</b> (<see cref="MaxConcurrentGroups" />, the user's Media Scan
///         concurrency setting). Synthesis/decoding is CPU-bound, so a sweep's cost is the library's total analysis
///         work divided by how many groups run at once; groups are independent — separate analyser pipeline and
///         provider each, and the loudness store serialises its own writes — which is what makes running them at
///         once safe. Each group still commits as a unit once fully measured, so it stays its own resume checkpoint:
///         a cancel drops the groups in flight but keeps the ones already committed. (A retro group is one module,
///         so the concurrency is across modules; a single tune's subsongs are still measured in sequence —
///         emulation is a sequential state machine that one tune can't parallelise.)
///     </para>
/// </summary>
internal sealed class LoudnessGroupMeasurer(
    ILoudnessAnalyser analyser,
    ILoudnessService loudnessService,
    IEnumerable<IDecodableSourceProvider> decodableSources,
    IMemoryMessageBus messageBus,
    MediaScanSettings mediaScanSettings,
    ILogger<LoudnessGroupMeasurer> logger)
{
    // How many groups are measured at once — the user's Media Scan concurrency setting, resolved against the
    // current CPU each sweep (so a preset scales with the machine and a mid-session change takes effect next
    // run). Synthesis/decoding is CPU-bound and parallel across groups — separate analyser pipeline and provider
    // each, and the loudness store serialises its own writes — so more groups buys near-linear speed-up; the
    // measurer draws no line between a retro group and a file group. mediaScanSettings is the live singleton the
    // host's MediaScanSettingsCoordinator keeps current from MediaScanSettingsChangedEvent.
    private int MaxConcurrentGroups => MediaScanConcurrency.Resolve(mediaScanSettings);

    /// <summary>
    ///     Measures the groups and stores the results, reporting progress as the work advances.
    ///     <para>
    ///         By default progress runs 0…(all tracks in the groups). A caller resuming over a larger set — the
    ///         pool-loudness node, whose pools already hold tracks analysed on an earlier run — passes
    ///         <paramref name="progressOffset" /> (the already-done tracks, counted from the start) and
    ///         <paramref name="progressTotal" /> (the whole pool's analysable tracks), so the reported
    ///         percentage reflects the pool as a whole rather than just this run's remainder.
    ///     </para>
    /// </summary>
    public async Task MeasureAsync(
        IReadOnlyList<LoudnessAnalysisGroup> groups, IWorkflowNodeContext context, CancellationToken cancellationToken,
        int progressOffset = 0, int? progressTotal = null)
    {
        var totalTracks = progressTotal ?? groups.Sum(g => g.Tracks.Length);
        var done = progressOffset;

        // Report the resume baseline up front — the tracks already measured on a prior run, out of the pool's
        // whole total — so the footer shows the correct "(X%)" the instant the work-set is known, instead of
        // sitting on a number-less "Resuming analysis…" until the first track of this run finishes measuring.
        if (totalTracks > 0)
        {
            context.ReportProgress(WorkflowNodeProgress.ForItems(done, totalTracks, string.Empty));
        }

        await Parallel.ForEachAsync(
            groups,
            new ParallelOptions
            {
                MaxDegreeOfParallelism = MaxConcurrentGroups,
                CancellationToken = cancellationToken
            },
            async (group, groupToken) =>
            {
                // Announce which pool this group belongs to as its measurement begins, so the Scan tab can
                // breathe that pool's tab for the duration — the deep-analysis analogue of the file walk's
                // per-pool started signal. Only when the producer labelled the group (so a pool is known).
                if (group.Label is { } startLabel)
                {
                    messageBus.Publish(new LoudnessGroupStartedEvent(startLabel.PoolId));
                }

                // A source with a decodable-source provider (retro) is synthesised to PCM; anything else is a
                // decodable file. Resolved once per group — every track in a group shares its source.
                var provider = decodableSources.FirstOrDefault(p => p.SourceId == group.SourceId);

                // Measure the whole group before writing anything: the album gain is a function of every track,
                // so a partially-analysed group has no computable album gain. Failures are collected too, but
                // only committed once the group is measured, so a mid-group cancel leaves the store untouched.
                var measured = new List<(TrackId TrackId, LoudnessMeasurement Measurement, TimeSpan Duration)>();
                var failed = new List<TrackId>();
                string? firstFailureReason = null;

                foreach (var track in group.Tracks)
                {
                    groupToken.ThrowIfCancellationRequested();

                    var (measurement, failureReason) = await MeasureTrackAsync(provider, track, groupToken);
                    if (measurement is null)
                    {
                        logger.LogWarning("Loudness analysis produced no result for '{Path}'", track.FilePath);
                        failed.Add(track.TrackId);
                        firstFailureReason ??= failureReason;
                    }
                    else
                    {
                        measured.Add((track.TrackId, measurement, track.Duration));

                        // Light this row now. The group's figures are not computable until every track is
                        // measured, so the store — and the real TrackLoudnessChangedEvent — wait for the
                        // commit below; without this the open track list sits entirely unlit for the whole
                        // run. Display only: nothing is written, so a cancelled run leaves no trace.
                        messageBus.Publish(new TrackLoudnessMeasuredEvent(group.SourceId, track.TrackId));
                    }

                    // Increment across lanes atomically; the bar counts finished tracks, not which one ticked.
                    var completed = Interlocked.Increment(ref done);
                    context.ReportProgress(
                        WorkflowNodeProgress.ForItems(completed, totalTracks, Path.GetFileName(track.FilePath)));
                }

                await CommitGroupAsync(group.SourceId, measured, failed);

                // Feed the Scan tab's found list — only when the producer gave the group a display label (the
                // engine carries the label opaquely). A group that measured something shows as Analysed; one
                // where nothing measured shows as a red Failed row with the reason, so a tune that can't be
                // analysed is visible rather than silently missing.
                if (group.Label is not { } label)
                {
                    return;
                }

                if (measured.Count > 0)
                {
                    messageBus.Publish(new LoudnessGroupAnalysedEvent(
                        label.PoolId, label.Source, label.Name, label.Subtitle, label.RelativePath, measured.Count));
                }
                else if (failed.Count > 0)
                {
                    messageBus.Publish(new LoudnessGroupFailedEvent(
                        label.PoolId, label.Source, label.Name,
                        firstFailureReason ?? "Could not analyse loudness.", label.RelativePath));
                }
            });
    }

    // Measures one track from a file or, when its source is provider-backed, from synthesised PCM. A source
    // that can't produce audio (a retro tune with no known length to render) throws from OpenPcmStreamAsync;
    // we treat that as an un-analysable track — a null measurement, so the caller records it Failed — exactly
    // as a file that won't decode returns null. Returns a short reason alongside a null measurement, for the
    // Scan tab's Failed row. Cancellation still propagates.
    private async Task<(LoudnessMeasurement? Measurement, string? FailureReason)> MeasureTrackAsync(
        IDecodableSourceProvider? provider, LoudnessAnalysisTrack track, CancellationToken cancellationToken)
    {
        if (provider is null)
        {
            var fileMeasurement = await analyser.AnalyseFileAsync(track.FilePath, cancellationToken);
            return (fileMeasurement, fileMeasurement is null ? "No measurable audio in the file." : null);
        }

        PcmStream stream;
        try
        {
            stream = await provider.OpenPcmStreamAsync(track.TrackId.ToString(), cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            logger.LogWarning(ex, "Could not open a PCM stream for '{Path}'", track.FilePath);
            return (null, ex.Message);
        }

        await using (stream)
        {
            var measurement = await analyser.AnalysePcmAsync(stream, cancellationToken);
            return (measurement, measurement is null ? "No measurable audio was produced." : null);
        }
    }

    private async Task CommitGroupAsync(
        SourceId sourceId,
        List<(TrackId TrackId, LoudnessMeasurement Measurement, TimeSpan Duration)> measured,
        List<TrackId> failed)
    {
        // The album figures are computed once across the group's measured tracks and denormalised onto each.
        var albumGain = AlbumLoudness.CombineGainDb(
            measured.Select(m => (m.Measurement.TrackGainDb, m.Duration)).ToList());
        var albumPeak = AlbumLoudness.CombinePeak(
            measured.Select(m => m.Measurement.TrackPeak).ToList());

        foreach (var (trackId, measurement, _) in measured)
        {
            await loudnessService.SetLoudnessAsync(sourceId, trackId, new Loudness(
                measurement.TrackGainDb, albumGain, measurement.TrackPeak, albumPeak,
                measurement.IntegratedLufs, measurement.ReferenceLufs, LoudnessOrigin.DeepAnalysis));
        }

        foreach (var trackId in failed)
        {
            await loudnessService.SetFailedAsync(sourceId, trackId);
        }
    }
}