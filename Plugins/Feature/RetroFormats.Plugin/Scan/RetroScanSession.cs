// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Diagnostics;
using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Aurena.UI;
using Microsoft.Extensions.Logging;
using RetroFormats.Plugin.Data.Repository;
using RetroFormats.Plugin.Events;

namespace RetroFormats.Plugin.Scan;

// One retro scan, start to finish, as the object the scan coordinator owns: it holds the scan scope,
// repository and accumulated state for the run, scans files into their collections as they stream in,
// and prunes / saves / re-indexes on completion. The coordinator disposes it in a finally, so the scope
// is freed even if the walk faults before CompleteScanAsync runs (structural safety, not a convention).
internal sealed class RetroScanSession(
    RetroScanService service,
    ScanScope<RetroContext> scope,
    RetroRepository repository,
    RetroScanState state,
    List<MediaPool> pools,
    HashSet<MediaPoolId> poolsWithTracks,
    IMemoryMessageBus messageBus,
    ILogger logger,
    Func<CancellationToken, Task> buildIndex,
    Action onDisposed) : IMediaScanSession
{
    private bool _disposed;

    public async Task ConsumeAsync(ScanUnit unit, IProgress<int> progress, CancellationToken ct)
    {
        // First scan of a pool (no track rows yet) lets every subsong skip its existence lookup. One unit is
        // one pool, so this is settled here rather than re-derived per file.
        state.SkipFindForCurrentPool = !poolsWithTracks.Contains(unit.Pool.Id);

        // Reading a module is pure and CPU-bound — a stat, the emulator parse, and for .ay a replay that can
        // run for seconds on a beeper tune — so it runs ahead on the thread pool while the database work stays
        // on this lane. The window is bounded and drained in order, so found-list rows and progress keep the
        // file order they have always had, and memory holds at most one parse per lane rather than the pool's.
        var files = unit.Files;
        var lanes = Math.Max(1, service.MaxParseConcurrency);
        var window = new Queue<(string File, Task<RetroFileParse?> Parse)>(lanes);
        var next = 0;

        try
        {
            while (next < files.Count || window.Count > 0)
            {
                ct.ThrowIfCancellationRequested();

                while (next < files.Count && window.Count < lanes)
                {
                    var file = files[next++];
                    window.Enqueue((file, Task.Run(() => service.ParseFile(unit.Pool, file, state, ct), ct)));
                }

                var (path, parse) = window.Dequeue();
                try
                {
                    // Null is a path that resolved outside the pool — nothing to stage, but it still counts
                    // towards the flush interval, as every visited file always has.
                    if (await parse is { } parsed)
                    {
                        await service.ApplyParsedFileAsync(repository, unit.Pool, parsed, state, ct);
                    }

                    if (++state.FilesSinceFlush >= RetroScanService.FlushInterval)
                    {
                        await RetroScanService.FlushAsync(state, ct);
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Retro scan failed for {FilePath}", path);
                }

                progress.Report(1);
            }
        }
        finally
        {
            // A cancelled or faulted walk leaves reads in flight whose results nothing will collect. Observe
            // them so a fault in one never resurfaces later as an unobserved task exception.
            while (window.Count > 0)
            {
                _ = window.Dequeue().Parse.ContinueWith(
                    static faulted => _ = faulted.Exception,
                    CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
            }
        }
    }

    public async Task CompleteScanAsync(CancellationToken ct)
    {
        // A cancelled scan never visited every file, so its touched-collection set is incomplete —
        // pruning then would delete collections that were simply not reached yet. Only prune on a full
        // run; either way, persist what was staged (with None, so a cancelled token can't abort the save
        // of work already done).
        var removedTrackIds = new List<TrackId>();
        var removedCollectionIds = new List<RetroCollectionId>();
        var pruneStart = Stopwatch.GetTimestamp();
        if (!ct.IsCancellationRequested)
        {
            removedTrackIds = await RetroScanService.RemoveOrphanedTracksAsync(repository, pools, ct);
            removedCollectionIds = await RetroScanService.RemoveOrphanedCollectionsAsync(repository, state, ct);
        }

        var pruneMs = (long)Stopwatch.GetElapsedTime(pruneStart).TotalMilliseconds;
        var saveStart = Stopwatch.GetTimestamp();
        state.Context.ChangeTracker.DetectChanges();
        await scope.UnitOfWork.SaveChangesAsync(CancellationToken.None);
        var saveMs = (long)Stopwatch.GetElapsedTime(saveStart).TotalMilliseconds;

        // With the prune committed to the DB, drop the same rows from the search index — the build below
        // only adds, so otherwise a pruned collection/track keeps surfacing in search but no longer
        // hydrates (the stale-hit "ghost" the data-loss incident surfaced through).
        service.RemoveFromSearchIndex(removedCollectionIds, removedTrackIds);

        var changed = state.FoundItemCount;

        // Index the newly-scanned collections off the same resumable diff (cheap — only the missing ids
        // are indexed). Skipped on cancellation; the partial work was still saved above.
        var indexStart = Stopwatch.GetTimestamp();
        if (!ct.IsCancellationRequested)
        {
            await buildIndex(ct);
        }

        var indexMs = (long)Stopwatch.GetElapsedTime(indexStart).TotalMilliseconds;

        // This run read every module against the current HVSC and AY default, so the next one can go back to
        // the cheap stat-and-skip. Only on a full run — a cancelled scan left modules unvisited, and their
        // durations must stay stale so the next scan picks them up.
        if (!ct.IsCancellationRequested)
        {
            service.RecordDurationInputsScanned();
        }

        // One breakdown of where the scan spent its time, so a slow run can be attributed to a phase rather
        // than guessed at. Parse = per-file emulator load/duration; Find = per-subsong existing-track lookups;
        // Flush = the periodic saves during the walk; then the completion prune / final save / index build.
        logger.LogInformation(
            "Retro scan timings: files={Files} warned={Warned} parse={ParseMs}ms find={FindMs}ms flush={FlushMs}ms " +
            "prune={PruneMs}ms save={SaveMs}ms index={IndexMs}ms",
            state.FilesParsed, state.WarnedItemCount, state.ParseMs, state.FindMs, state.FlushMs, pruneMs, saveMs,
            indexMs);

        messageBus.Publish(new RetroLibraryLoadedEvent());
        messageBus.Publish(new MediaLibraryScanCompletedEvent(MediaLibraryIds.RetroMediaLibraryId, changed, []));
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await scope.DisposeAsync();
        onDisposed();
    }
}