// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Immutable;
using Aurena.Core;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using RetroFormats.Plugin.Data.Repository;

namespace RetroFormats.Plugin.LoudnessAnalysis;

// The retro plugin's contribution to the Scan tab's per-pool deep-loudness node: at run time (after the scan
// has reconciled the given pools) it enumerates the retro subsongs living in those pools that still need deep
// analysis and hands back one group per module. Policy to the node's mechanism — the node measures whatever
// groups its sources produce and never learns these are chiptunes. Reuses RetroLoudnessGroups +
// RetroLoudnessResume, so a re-scan resumes rather than re-measuring an already-deep module.
internal sealed class RetroLoudnessGroupSource(
    IServiceScopeFactory scopeFactory,
    ILoudnessService loudnessService) : ILoudnessGroupSource
{
    public async Task<LoudnessGroupSet> BuildGroupsAsync(
        ImmutableArray<MediaPoolId> pools, CancellationToken cancellationToken)
    {
        if (pools.IsDefaultOrEmpty)
        {
            return LoudnessGroupSet.Empty;
        }

        List<Data.Models.RetroTrack> tracks;
        using (var scope = scopeFactory.CreateScope())
        {
            tracks = await scope.ServiceProvider.GetRequiredService<RetroRepository>()
                .GetAllTracksAsync(cancellationToken);
        }

        var poolSet = pools.ToHashSet();
        var scoped = tracks.Where(t => t.MediaPoolId is { } id && poolSet.Contains(id)).ToList();

        var parameters = RetroLoudnessGroups.Build(scoped, RetroLoudnessResume.NeedsDeep(loudnessService));

        // Only subsongs with a known length can be rendered/analysed, so they are the pool's eligible total —
        // the denominator for progress, matching what RetroLoudnessGroups.Build itself considers.
        var eligibleTotal = scoped.Count(t => t.Duration > TimeSpan.Zero);

        return new LoudnessGroupSet(parameters?.Groups ?? [], eligibleTotal);
    }
}
