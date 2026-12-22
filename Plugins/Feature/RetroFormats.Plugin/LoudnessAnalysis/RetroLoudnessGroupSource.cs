// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using System.Diagnostics;
using Aurena.Core;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Data.Repository;

namespace RetroFormats.Plugin.LoudnessAnalysis;

// The retro plugin's contribution to the Scan tab's per-pool deep-loudness node: at run time (after the scan
// has reconciled the given pools) it enumerates the retro subsongs living in those pools that still need deep
// analysis and hands back one group per module. Policy to the node's mechanism — the node measures whatever
// groups its sources produce and never learns these are chiptunes. Reuses RetroLoudnessGroups +
// RetroLoudnessResume, so a re-scan resumes rather than re-measuring an already-deep module.
internal sealed class RetroLoudnessGroupSource(
    IServiceScopeFactory scopeFactory,
    ILoudnessService loudnessService,
    ILogger<RetroLoudnessGroupSource> logger) : ILoudnessGroupSource
{
    public SourceId SourceId => RetroTrack.Source;

    // One collection, asked for by name from its context menu. The collection id is this source's own scope
    // key — the engine carried it opaquely — resolved here at run time so a replayed workflow re-reads the
    // collection rather than trusting a group list frozen at submit. A collection still groups one module per
    // file (its subsongs share a loudness), so a multi-file collection yields several groups. Force re-measures
    // modules already deep-analysed, which is what an explicit request means. Labels are dropped: this run
    // feeds no Scan-tab found list, and stray "Analysed" rows in a pool nobody is scanning read as a phantom
    // scan.
    public async Task<LoudnessGroupSet> BuildScopeGroupsAsync(
        LoudnessAnalysisScope scope, CancellationToken cancellationToken)
    {
        if (!RetroCollectionId.TryParse(scope.Key, out var collectionId) || collectionId == RetroCollectionId.Empty)
        {
            return LoudnessGroupSet.Empty;
        }

        List<RetroLoudnessTrack> tracks;
        using (var serviceScope = scopeFactory.CreateScope())
        {
            tracks = await serviceScope.ServiceProvider.GetRequiredService<RetroRepository>()
                .GetLoudnessTracksInCollectionAsync(collectionId, cancellationToken);
        }

        var needsDeep = scope.Force
            ? _ => true
            : RetroLoudnessResume.NeedsDeep(loudnessService);

        var groups = RetroLoudnessGroups.Build(tracks, needsDeep)
            .Select(group => group with
            {
                Label = null
            })
            .ToImmutableArray();

        // Only subsongs with a known length can be rendered, so they are this collection's eligible total —
        // the same gate RetroLoudnessGroups.Build applies.
        return new LoudnessGroupSet(groups, tracks.Count(t => t.Duration > TimeSpan.Zero));
    }

    public async Task<LoudnessGroupSet> BuildGroupsAsync(
        ImmutableArray<MediaPoolId> pools, CancellationToken cancellationToken)
    {
        if (pools.IsDefaultOrEmpty)
        {
            return LoudnessGroupSet.Empty;
        }

        List<RetroLoudnessTrack> tracks;
        var queryStart = Stopwatch.GetTimestamp();
        using (var scope = scopeFactory.CreateScope())
        {
            tracks = await scope.ServiceProvider.GetRequiredService<RetroRepository>()
                .GetLoudnessTracksInPoolsAsync(pools.ToHashSet(), cancellationToken);
        }

        var queryMs = (long)Stopwatch.GetElapsedTime(queryStart).TotalMilliseconds;

        var buildStart = Stopwatch.GetTimestamp();
        var groups = RetroLoudnessGroups.Build(tracks, RetroLoudnessResume.NeedsDeep(loudnessService));

        // Only subsongs with a known length can be rendered/analysed, so they are the pool's eligible total —
        // the denominator for progress, matching what RetroLoudnessGroups.Build itself considers.
        var eligibleTotal = tracks.Count(t => t.Duration > TimeSpan.Zero);
        var buildMs = (long)Stopwatch.GetElapsedTime(buildStart).TotalMilliseconds;

        // Both phases of the deep-loudness enumeration, so the silent gap before analysis progress starts can
        // be split into "read the pool's track rows" versus "group + resume-filter them in memory".
        logger.LogInformation(
            "Retro loudness enumeration: rows={Rows} groups={Groups} query={QueryMs}ms build={BuildMs}ms",
            tracks.Count, groups.Length, queryMs, buildMs);

        return new LoudnessGroupSet(groups, eligibleTotal);
    }
}