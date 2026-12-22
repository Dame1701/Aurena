// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core.TypedIds;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Settings;

namespace RetroFormats.Plugin.Scan;

// Decides when a scan must re-read modules it would otherwise skip as unchanged.
//
// The walk skips any file whose modified-time and size match the signature stored at the last scan, on the
// assumption that an untouched file still has current titles, subsongs and durations. That holds for every
// format whose durations come out of the file — but not for the two that take them from outside it:
//
//   .sid   per-subsong lengths come from the HVSC song-length database, located by HvscPath
//   .ay    tunes declaring no length fall back to DefaultAyLengthSeconds (AyWorker.EndFrameFor)
//   POKEY  the same, from DefaultAsapLengthSeconds (AsapWorker), across every format ASAP claims
//
// When one of those inputs changes, the durations already stored are stale even though not one file has
// changed on disk, and the skip would preserve them indefinitely. That is not merely cosmetic: a SID left at
// a zero duration is silently excluded from deep loudness analysis, and an .ay carries the old default for
// as long as the library stands.
internal static class ExternalDurationRefresh
{
    private const string SidExtension = ".sid";
    private const string AyExtension = ".ay";

    // The formats ASAP claims, all sharing the one fallback length. Listed here rather than read from
    // AsapWorker because that project is deliberately self-contained so it can be offered upstream — an
    // Aurena-only accessor would not belong in it. ExternalDurationRefreshTests holds the two lists to
    // each other (the test project can see the agent's internals), so a format added there fails the build
    // rather than silently going stale here.
    //
    // Includes ".fc", which ASAP and FutureComposer both claim — routing is decided per file at scan time
    // (RetroAgentRegistry), so it cannot be resolved statically. Including it costs a re-parse of the
    // FutureComposer .fc files when the POKEY default changes; excluding it would leave the ASAP ones stale.
    private static readonly ImmutableArray<string> AsapExtensions =
    [
        ".sap", ".cmc", ".cm3", ".cmr", ".cms", ".dmc", ".dlt",
        ".mpt", ".mpd", ".rmt", ".tmc", ".tm8", ".tm2", ".fc"
    ];

    // The formats whose stored durations this run can no longer trust, because the input they depend on
    // differs from the one the last completed scan used. Empty in the steady state, which is what keeps the
    // cheap stat-and-skip over the whole collection on every ordinary re-scan.
    public static IReadOnlyList<string> StaleFormats(RetroFormatsSettings settings)
    {
        var stale = new List<string>();

        if (!string.Equals(settings.HvscPath, settings.LastScannedHvscPath, StringComparison.Ordinal))
        {
            stale.Add(SidExtension);
        }

        if (settings.DefaultAyLengthSeconds != settings.LastScannedDefaultAyLengthSeconds)
        {
            stale.Add(AyExtension);
        }

        if (settings.DefaultAsapLengthSeconds != settings.LastScannedDefaultAsapLengthSeconds)
        {
            stale.AddRange(AsapExtensions);
        }

        return stale;
    }

    // Forgets those formats' signatures so the walk re-parses them this run instead of skipping them.
    // Returns how many were dropped, for the log. Every other format keeps its signature — their durations
    // come out of the file, so re-parsing them would be cost for nothing.
    public static int DropSignatures(
        Dictionary<(MediaPoolId PoolId, string RelativePath), RetroFileSignature> signatures,
        IReadOnlyList<string> staleFormats)
    {
        if (staleFormats.Count == 0)
        {
            return 0;
        }

        var stale = signatures.Keys
            .Where(key => staleFormats.Contains(
                Path.GetExtension(key.RelativePath), StringComparer.OrdinalIgnoreCase))
            .ToList();

        foreach (var key in stale)
        {
            signatures.Remove(key);
        }

        return stale.Count;
    }

    // Records the inputs this run actually read against, so the next scan re-reads only when one changes
    // again. Reports whether anything moved, so the caller persists only a real change.
    public static bool RecordScanned(RetroFormatsSettings settings)
    {
        if (StaleFormats(settings).Count == 0)
        {
            return false;
        }

        settings.LastScannedHvscPath = settings.HvscPath;
        settings.LastScannedDefaultAyLengthSeconds = settings.DefaultAyLengthSeconds;
        settings.LastScannedDefaultAsapLengthSeconds = settings.DefaultAsapLengthSeconds;
        return true;
    }
}