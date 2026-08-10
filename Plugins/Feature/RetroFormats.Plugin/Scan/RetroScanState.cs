// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Data.Repository;

namespace RetroFormats.Plugin.Scan;

// The accumulated state of one retro scan, owned by the RetroScanSession for the run: the find-or-update
// caches, the touched/created/updated sets that drive orphan pruning and the found-list, and the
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

    // Collections created during this scan (reported as "found"/New) and pre-existing collections
    // already reported as "updated" — together they keep each collection to one found-list row.
    public HashSet<RetroCollectionId> NewlyCreatedCollectionIds { get; } = [];
    public HashSet<RetroCollectionId> ReportedUpdatedCollectionIds { get; } = [];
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