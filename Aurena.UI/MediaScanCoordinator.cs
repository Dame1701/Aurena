// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Serilog;

namespace Aurena.UI;

/// <summary>
///     Walks every media pool's directory tree exactly once and dispatches each directory to the
///     <see cref="IMediaScanConsumer" />s that claim files in it. A single shared walk (rather than
///     one per plugin) avoids a double directory enumeration — and because dispatch is sequential on
///     this one walk thread, each consumer's commit completes before the next consumer touches the
///     same SQLite file, so two plugins never write concurrently.
/// </summary>
public sealed class MediaScanCoordinator(
    IEnumerable<IMediaScanConsumer> consumers,
    IMediaPoolService mediaPoolService,
    IPoolStorage poolStorage,
    IMemoryMessageBus messageBus,
    Func<DateTime>? clock = null) : IMediaScanCoordinator
{
    // UTC now, injectable so the last-scanned stamp is assertable with a fixed clock in tests.
    private readonly Func<DateTime> _clock = clock ?? (() => DateTime.UtcNow);

    // Guards the _cts handle against the dispose/null in ScanAsync's finally racing Cancel().
    private readonly Lock _ctsGate = new();
    private CancellationTokenSource? _cts;

    // 0 = idle, 1 = scanning. An int (not a bool) so the start gate is a single atomic
    // compare-and-swap — two concurrent ScanAsync calls can't both pass a check-then-set.
    private int _scanning;

    public bool IsScanning => Volatile.Read(ref _scanning) == 1;

    /// <summary>
    ///     Runs one full scan: a count pass for the total, then the single walk. Returns the problems
    ///     hit (per directory / consumer), empty on a clean run. A scan already in progress is a no-op.
    ///     Pass <paramref name="poolIds" /> to scan only those pools; null (the default) scans every pool.
    /// </summary>
    public async Task<IReadOnlyList<string>> ScanAsync(
        IReadOnlyCollection<MediaPoolId>? poolIds = null, CancellationToken externalCt = default)
    {
        var scanConsumers = consumers.ToList();

        // Atomic start gate: claim the idle->scanning transition, or bail if a scan is already running.
        if (scanConsumers.Count == 0 || Interlocked.CompareExchange(ref _scanning, 1, 0) != 0)
        {
            return [];
        }

        var cts = CancellationTokenSource.CreateLinkedTokenSource(externalCt);
        lock (_ctsGate)
        {
            _cts = cts;
        }

        try
        {
            // Offload the whole walk (synchronous directory enumeration + per-file consumer work) to a
            // background thread so a caller on the UI thread never blocks.
            return await Task.Run(() => RunScanAsync(scanConsumers, poolIds, cts.Token), cts.Token);
        }
        finally
        {
            // Null the shared handle under the gate before disposing the local, so a concurrent Cancel()
            // either cancels the still-live source or sees null — never touches a disposed one.
            lock (_ctsGate)
            {
                _cts = null;
            }

            cts.Dispose();
            Volatile.Write(ref _scanning, 0);
        }
    }

    public void Cancel()
    {
        lock (_ctsGate)
        {
            _cts?.Cancel();
        }
    }

    private async Task<IReadOnlyList<string>> RunScanAsync(
        List<IMediaScanConsumer> scanConsumers, IReadOnlyCollection<MediaPoolId>? poolIds, CancellationToken ct)
    {
        var errors = new List<string>();
        var progress = new ScanProgress(messageBus);

        // The pools this run actually reached, stamped with their last-scanned time once the walk ends (below).
        // Collected as each pool's tree finishes, so a cancel mid-run still records the pools already walked and
        // leaves the interrupted / never-reached ones untouched.
        var walkedPoolIds = new List<MediaPoolId>();

        // Each consumer's session is owned here for the whole run: the outer finally disposes every
        // session that was opened — even if the walk faults or CompleteScanAsync is never reached — so a
        // begun-but-unfinished scan can never leak its DI scope.
        var participants = new List<ScanParticipant>();

        try
        {
            var candidatePools = (await mediaPoolService.GetAllAsync())
                .Where(p => poolIds is null || poolIds.Contains(p.Id))
                .ToList();

            // Partition by reachability, not mere existence. An Online pool is walked; an Offline network
            // pool is preserved and its scan deferred (it will return with its data intact, so it's no
            // error); an Invalid pool — a Local Folder whose directory is gone — is the one true error and
            // is surfaced. This is the offline-vs-broken distinction NAS support turns on.
            var pools = new List<MediaPool>();
            foreach (var pool in candidatePools)
            {
                switch (poolStorage.ProbeReachability(pool))
                {
                    case PoolReachability.Online:
                        pools.Add(pool);
                        break;
                    case PoolReachability.Offline:
                        Log.Logger.Information(
                            "Media pool {Pool} is offline; preserving it and deferring its scan", pool.Name);
                        break;
                    case PoolReachability.Invalid:
                        errors.Add(
                            $"Media pool '{pool.Name}' points at a location that no longer exists: {pool.RootPath}");
                        break;
                }
            }

            messageBus.Publish(new MediaScanStartedEvent(CountClaimedFiles(pools, scanConsumers, errors)));

            // The pools this run actually walks — the consumers must scope their orphan pruning to these,
            // or a partial scan (a subset selected) would prune the libraries of every unscanned pool.
            var scannedPoolIds = pools.Select(p => p.Id).ToList();

            foreach (var consumer in scanConsumers)
            {
                participants.Add(new ScanParticipant(consumer, await consumer.BeginScanAsync(scannedPoolIds, ct)));
            }

            try
            {
                foreach (var pool in pools)
                {
                    ct.ThrowIfCancellationRequested();

                    // Mark this pool as the one now being walked, so the Scan hub can show which pool is
                    // active. The loop is sequential, so the next pool's event supersedes this one; the
                    // hub clears the marker when the scan ends or is cancelled.
                    messageBus.Publish(new MediaScanPoolStartedEvent(pool.Id));
                    await ScanTreeAsync(pool, pool.RootPath, participants, progress, errors, ct);
                    walkedPoolIds.Add(pool.Id);
                }
            }
            finally
            {
                // Always let every consumer flush and prune, even on cancellation or a mid-walk fault,
                // so partial work is persisted rather than abandoned in the change tracker.
                foreach (var participant in participants)
                {
                    try
                    {
                        await participant.Session.CompleteScanAsync(ct);
                    }
                    catch (Exception ex)
                    {
                        errors.Add($"{participant.Consumer.Label}: finalising the scan failed — {ex.Message}");
                        Log.Logger.Error(ex, "Scan consumer {Consumer} failed to complete",
                            participant.Consumer.Label);
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Cancellation is a normal exit — the consumers were still completed in the finally above.
        }
        catch (Exception ex)
        {
            errors.Add($"The scan failed unexpectedly: {ex.Message}");
            Log.Logger.Error(ex, "Media scan failed unexpectedly");
        }
        finally
        {
            // Structural disposal of every opened session, regardless of how the run ended.
            foreach (var participant in participants)
            {
                try
                {
                    await participant.Session.DisposeAsync();
                }
                catch (Exception ex)
                {
                    Log.Logger.Error(ex, "Scan consumer {Consumer} failed to dispose its session",
                        participant.Consumer.Label);
                }
            }
        }

        // Record when each walked pool was last scanned — one batched write, after the walk, so the Scan tab can
        // show "Last scanned: …" when idle. Reached on every exit (clean, cancelled, faulted), since the catches
        // above swallow to here; a pool never reached this run keeps its previous stamp.
        if (walkedPoolIds.Count > 0)
        {
            try
            {
                await mediaPoolService.SetLastScannedAsync(walkedPoolIds, _clock());
            }
            catch (Exception ex)
            {
                Log.Logger.Error(ex, "Failed to record the last-scanned time for the walked media pools");
            }
        }

        // The same unreadable directory can be reported by both the count pass and the walk (and by the
        // walk's separate files/sub-directory reads); collapse identical messages so the banner lists
        // each problem once.
        return errors.Distinct().ToList();
    }

    private async Task ScanTreeAsync(MediaPool pool, string directory, IReadOnlyList<ScanParticipant> participants,
        IProgress<int> progress, List<string> errors, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        // A folder a plugin has opted out of the scan (a podcast download area, say) is skipped here — files
        // and subtree alike — so its contents never become spurious library items. Mechanism only: see
        // MediaScanExclusion. The count pass below prunes the same subtrees so progress still reaches 100%.
        if (MediaScanExclusion.IsExcluded(directory))
        {
            return;
        }

        var files = SafeEnumerate(() => poolStorage.EnumerateFiles(directory), directory, errors);
        if (files.Length > 0)
        {
            foreach (var (consumer, session) in participants)
            {
                var claimed = files.Where(f => Claims(consumer, f)).ToList();
                if (claimed.Count == 0)
                {
                    continue;
                }

                try
                {
                    if (consumer.Mode == ScanMode.ByDirectory)
                    {
                        await session.ConsumeAsync(new ScanUnit(pool, directory, claimed), progress, ct);
                    }
                    else
                    {
                        foreach (var file in claimed)
                        {
                            ct.ThrowIfCancellationRequested();
                            await session.ConsumeAsync(new ScanUnit(pool, directory, [file]), progress, ct);
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    errors.Add($"{consumer.Label} — '{directory}': {ex.Message}");
                    Log.Logger.Error(ex, "Scan consumer {Consumer} failed on {Directory}", consumer.Label, directory);
                }
            }
        }

        foreach (var subDirectory in SafeEnumerate(() => poolStorage.EnumerateDirectories(directory), directory, errors))
        {
            ct.ThrowIfCancellationRequested();
            await ScanTreeAsync(pool, subDirectory, participants, progress, errors, ct);
        }
    }

    // The total counts each file once per consumer that claims it, matching the per-file progress
    // ticks (a file claimed by two consumers is processed — and ticked — twice). This mirrors the walk's
    // own recursion — same per-directory enumeration, same scan-exclusion pruning — so an excluded subtree
    // is left out of both the total and the walk, and progress still reaches 100%. Inaccessible directories
    // are recorded and skipped (via SafeEnumerate) rather than aborting the count — and so the whole scan —
    // and reported again when the walk reaches them (the duplicate message is de-duped).
    private int CountClaimedFiles(
        IReadOnlyList<MediaPool> pools, IReadOnlyList<IMediaScanConsumer> scanConsumers, List<string> errors)
    {
        var total = 0;
        foreach (var pool in pools)
        {
            total += CountClaimedInTree(pool.RootPath, scanConsumers, errors);
        }

        return total;
    }

    private int CountClaimedInTree(
        string directory, IReadOnlyList<IMediaScanConsumer> scanConsumers, List<string> errors)
    {
        if (MediaScanExclusion.IsExcluded(directory))
        {
            return 0;
        }

        var total = 0;
        foreach (var file in SafeEnumerate(() => poolStorage.EnumerateFiles(directory), directory, errors))
        {
            foreach (var consumer in scanConsumers)
            {
                if (Claims(consumer, file))
                {
                    total++;
                }
            }
        }

        foreach (var subDirectory in SafeEnumerate(() => poolStorage.EnumerateDirectories(directory), directory, errors))
        {
            total += CountClaimedInTree(subDirectory, scanConsumers, errors);
        }

        return total;
    }

    // The one place a file becomes scan work, so the OS-junk filter belongs here: both the walk and the
    // count pass go through it, which keeps the progress total and the files actually dispatched in step.
    private static bool Claims(IMediaScanConsumer consumer, string filePath)
        => !FileTypes.IsOsJunkFile(filePath)
           && consumer.FileExtensions.Contains(Path.GetExtension(filePath).TrimStart('.'));

    // An inaccessible directory (permissions, an unmounted share) is recorded and skipped rather than
    // aborting the whole walk.
    private static T[] SafeEnumerate<T>(Func<T[]> enumerate, string directory, List<string> errors)
    {
        try
        {
            return enumerate();
        }
        catch (Exception ex)
        {
            errors.Add($"Could not read '{directory}': {ex.Message}");
            return [];
        }
    }

    // One consumer paired with the session it opened for this run; the consumer supplies the dispatch
    // metadata (Mode / claimed extensions) while the session does the work and owns the scope.
    private readonly record struct ScanParticipant(IMediaScanConsumer Consumer, IMediaScanSession Session);

    // Publishes one progress tick per file a consumer reports, on the walk thread (PublishSync) so a
    // 58k-file scan doesn't queue 58k thread-pool work items.
    private sealed class ScanProgress(IMemoryMessageBus messageBus) : IProgress<int>
    {
        public void Report(int value)
        {
            messageBus.PublishSync(new MediaScanProgressEvent());
        }
    }
}