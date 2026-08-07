// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Immutable;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using RetroFormats.Plugin.Data.Models;

namespace RetroFormats.Plugin.LoudnessAnalysis;

// Turns the retro library into the analyse-loudness node's groups. Retro's "album" is one module file: a
// SID/AY/… carries several subsongs, each its own RetroTrack, and they share a loudness the way an album's
// tracks do — so one file = one group, keyed by the single retro source. The node never sees these as files;
// a retro group's source is provider-backed, so the node measures each subsong from synthesised PCM. Pure,
// so the enumeration is unit-tested without a repository.
internal static class RetroLoudnessGroups
{
    // Builds one group per module that still needs analysis, or null when nothing does. The resume unit is the
    // whole module: its loudness is combined across every subsong, so a module with any un-deep-analysed
    // subsong is measured in full, while one already entirely deep-analysed (or failed) is dropped. The
    // needsDeep predicate carries that per-subsong decision (from the loudness store); an always-true one
    // reproduces a forced re-scan. The stored (pool-relative) FilePath both groups a module's subsongs and
    // labels progress — the provider resolves the real path from the track id when it synthesises.
    //
    // Only subsongs with a known length are included: a tune with no length (a SID absent from the HVSC
    // song-lengths database) renders nothing, so the provider refuses it. Excluding them here — the same gate
    // the provider applies — means we never queue a track we know can't be analysed, rather than measuring it
    // and logging a "no known length" failure per subsong. A module whose subsongs all lack a length yields no
    // group at all.
    public static AnalyseLoudnessNodeParameters? Build(
        IReadOnlyList<RetroLoudnessTrack> tracks, Func<TrackId, bool> needsDeep)
    {
        var groups = tracks
            .Where(t => t.Duration > TimeSpan.Zero)
            .GroupBy(t => t.FilePath)
            .Where(module => module.Any(t => needsDeep(t.Id)))
            .Select(module => new LoudnessAnalysisGroup(
                RetroTrack.Source,
                module
                    .Select(t => new LoudnessAnalysisTrack(t.Id, t.FilePath, t.Duration))
                    .ToImmutableArray(),
                LabelFor(module)))
            .ToImmutableArray();

        return groups.Length == 0 ? null : new AnalyseLoudnessNodeParameters(groups);
    }

    // The Scan-tab found-list label for a module: its display name and subsong count, keyed to the pool it
    // lives in. All a module's subsongs share the file path and pool, so any of them carries these.
    private static LoudnessGroupLabel LabelFor(IGrouping<string, RetroLoudnessTrack> module)
    {
        var first = module.First();
        var subsongs = module.Count();
        var subtitle = subsongs == 1 ? "1 subsong" : $"{subsongs} subsongs";
        return new LoudnessGroupLabel(
            first.MediaPoolId ?? default, "Retro Collections", first.DisplayFileName, subtitle, first.FilePath);
    }
}
