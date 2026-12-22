// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Data.Repository;

namespace RetroFormats.Plugin.Scan;

// The accumulated state of one retro scan, owned by the RetroScanSession for the run: the find-or-update
// caches, the touched-collection set that drives orphan pruning, the found-item tally, and the
// per-pool / per-batch flags. The session creates one and threads it through the scan helpers.
internal sealed class RetroScanState(
    Dictionary<(string DirPath, MediaPoolId? PoolId), RetroCollection> collectionCache,
    Dictionary<(MediaPoolId PoolId, string RelativePath), RetroFileSignature> fileSignatures,
    RetroContext context,
    IUnitOfWork<RetroContext> unitOfWork)
{
    public Dictionary<(string DirPath, MediaPoolId? PoolId), RetroCollection> CollectionCache => collectionCache;

    // Per-file scan signatures loaded once at scan start, keyed by (pool, pool-relative path). The walk uses
    // this to skip re-parsing a module whose file is unchanged since the last scan. Empty for a first-scanned
    // pool (no rows yet), so every file there is parsed.
    public Dictionary<(MediaPoolId PoolId, string RelativePath), RetroFileSignature> FileSignatures
        => fileSignatures;
    public HashSet<RetroCollectionId> TouchedCollectionIds { get; } = [];
    public HashSet<MediaPoolId> ScannedPoolIds { get; } = [];

    // Count of module files surfaced to the found-list this scan (one per new or changed file) — the
    // "items changed" tally the completion event carries to gate post-scan work.
    public int FoundItemCount { get; set; }

    // Count of files the scan could not read (no agent / load / init failure) and surfaced as Warning rows.
    // Kept apart from FoundItemCount so a skip never counts as a change that gates post-scan work.
    public int WarnedItemCount { get; set; }
    public RetroContext Context => context;
    public IUnitOfWork<RetroContext> UnitOfWork => unitOfWork;

    // Set per pool: true while scanning a pool that has no existing track rows (first scan).
    public bool SkipFindForCurrentPool { get; set; }

    // Files processed since the last flush; drives the periodic SaveChanges + ChangeTracker.Clear.
    public int FilesSinceFlush { get; set; }

    // ── Scan-cost diagnostics ────────────────────────────────────────────────────
    // Wall-clock accumulated across the walk and logged once at completion, so a slow scan's cost can be
    // attributed to a phase (emulator parse vs per-subsong DB lookup vs the periodic flush) instead of guessed.
    // Cheap to keep: a couple of Stopwatch reads per file against work measured in milliseconds.
    public long ParseMs { get; set; }
    public long FindMs { get; set; }
    public long FlushMs { get; set; }
    public int FilesParsed { get; set; }
}