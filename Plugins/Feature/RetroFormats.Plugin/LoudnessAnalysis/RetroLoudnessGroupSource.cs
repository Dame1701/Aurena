// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Immutable;
using System.Diagnostics;
using Aurena.Core;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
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
    public async Task<LoudnessGroupSet> BuildGroupsAsync(
        ImmutableArray<MediaPoolId> pools, CancellationToken cancellationToken)
    {
        if (pools.IsDefaultOrEmpty)
        {
            return LoudnessGroupSet.Empty;
        }

        List<Data.Models.RetroLoudnessTrack> tracks;
        var queryStart = Stopwatch.GetTimestamp();
        using (var scope = scopeFactory.CreateScope())
        {
            tracks = await scope.ServiceProvider.GetRequiredService<RetroRepository>()
                .GetLoudnessTracksInPoolsAsync(pools.ToHashSet(), cancellationToken);
        }

        var queryMs = (long)Stopwatch.GetElapsedTime(queryStart).TotalMilliseconds;

        var buildStart = Stopwatch.GetTimestamp();
        var parameters = RetroLoudnessGroups.Build(tracks, RetroLoudnessResume.NeedsDeep(loudnessService));

        // Only subsongs with a known length can be rendered/analysed, so they are the pool's eligible total —
        // the denominator for progress, matching what RetroLoudnessGroups.Build itself considers.
        var eligibleTotal = tracks.Count(t => t.Duration > TimeSpan.Zero);
        var buildMs = (long)Stopwatch.GetElapsedTime(buildStart).TotalMilliseconds;

        // Both phases of the deep-loudness enumeration, so the silent gap before analysis progress starts can
        // be split into "read the pool's track rows" versus "group + resume-filter them in memory".
        logger.LogInformation(
            "Retro loudness enumeration: rows={Rows} groups={Groups} query={QueryMs}ms build={BuildMs}ms",
            tracks.Count, parameters?.Groups.Length ?? 0, queryMs, buildMs);

        return new LoudnessGroupSet(parameters?.Groups ?? [], eligibleTotal);
    }
}
