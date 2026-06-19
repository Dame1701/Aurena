// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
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
    IMemoryMessageBus messageBus)
{
    private CancellationTokenSource? _cts;

    public bool IsScanning { get; private set; }

    /// <summary>
    ///     Runs one full scan: a count pass for the total, then the single walk. Returns the problems
    ///     hit (per directory / consumer), empty on a clean run. A scan already in progress is a no-op.
    /// </summary>
    public async Task<IReadOnlyList<string>> ScanAsync(CancellationToken externalCt = default)
    {
        var scanConsumers = consumers.ToList();
        if (IsScanning || scanConsumers.Count == 0)
        {
            return [];
        }

        IsScanning = true;
        _cts = CancellationTokenSource.CreateLinkedTokenSource(externalCt);
        var ct = _cts.Token;

        try
        {
            // Offload the whole walk (synchronous directory enumeration + per-file consumer work) to a
            // background thread so a caller on the UI thread never blocks.
            return await Task.Run(() => RunScanAsync(scanConsumers, ct), ct);
        }
        finally
        {
            IsScanning = false;
            _cts.Dispose();
            _cts = null;
        }
    }

    private async Task<IReadOnlyList<string>> RunScanAsync(
        List<IMediaScanConsumer> scanConsumers, CancellationToken ct)
    {
        var errors = new List<string>();
        var progress = new ScanProgress(messageBus);

        try
        {
            var pools = (await mediaPoolService.GetAllAsync())
                .Where(p => Directory.Exists(p.RootPath))
                .ToList();

            messageBus.Publish(new MediaScanStartedEvent(CountClaimedFiles(pools, scanConsumers, errors)));

            foreach (var consumer in scanConsumers)
            {
                await consumer.BeginScanAsync(ct);
            }

            try
            {
                foreach (var pool in pools)
                {
                    ct.ThrowIfCancellationRequested();
                    await ScanTreeAsync(pool, pool.RootPath, scanConsumers, progress, errors, ct);
                }
            }
            finally
            {
                // Always let every consumer flush and prune, even on cancellation or a mid-walk fault,
                // so partial work is persisted rather than abandoned in the change tracker.
                foreach (var consumer in scanConsumers)
                {
                    try
                    {
                        await consumer.CompleteScanAsync(ct);
                    }
                    catch (Exception ex)
                    {
                        errors.Add($"{consumer.Label}: finalising the scan failed — {ex.Message}");
                        Log.Logger.Error(ex, "Scan consumer {Consumer} failed to complete", consumer.Label);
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

        // The same unreadable directory can be reported by both the count pass and the walk (and by the
        // walk's separate files/sub-directory reads); collapse identical messages so the banner lists
        // each problem once.
        return errors.Distinct().ToList();
    }

    public void Cancel()
    {
        _cts?.Cancel();
    }

    private async Task ScanTreeAsync(MediaPool pool, string directory, IReadOnlyList<IMediaScanConsumer> scanConsumers,
        IProgress<int> progress, List<string> errors, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var files = SafeEnumerate(() => Directory.GetFiles(directory), directory, errors);
        if (files.Length > 0)
        {
            foreach (var consumer in scanConsumers)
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
                        await consumer.ConsumeAsync(new ScanUnit(pool, directory, claimed), progress, ct);
                    }
                    else
                    {
                        foreach (var file in claimed)
                        {
                            ct.ThrowIfCancellationRequested();
                            await consumer.ConsumeAsync(new ScanUnit(pool, directory, [file]), progress, ct);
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

        foreach (var subDirectory in SafeEnumerate(() => Directory.GetDirectories(directory), directory, errors))
        {
            ct.ThrowIfCancellationRequested();
            await ScanTreeAsync(pool, subDirectory, scanConsumers, progress, errors, ct);
        }
    }

    // The total counts each file once per consumer that claims it, matching the per-file progress
    // ticks (a file claimed by two consumers is processed — and ticked — twice). An unreadable pool
    // root (e.g. a macOS-protected folder, an unmounted share) is recorded and skipped rather than
    // aborting the count — and so the whole scan — before the walk even starts; the user sees it in
    // the error banner. Inaccessible *sub*directories are skipped by IgnoreInaccessible here and
    // reported when the walk reaches them via SafeEnumerate (the duplicate message is de-duped).
    private static int CountClaimedFiles(
        IReadOnlyList<MediaPool> pools, IReadOnlyList<IMediaScanConsumer> scanConsumers, List<string> errors)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        var total = 0;
        foreach (var pool in pools)
        {
            try
            {
                foreach (var file in Directory.EnumerateFiles(pool.RootPath, "*", options))
                {
                    foreach (var consumer in scanConsumers)
                    {
                        if (Claims(consumer, file))
                        {
                            total++;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                errors.Add($"Could not read '{pool.RootPath}': {ex.Message}");
            }
        }

        return total;
    }

    private static bool Claims(IMediaScanConsumer consumer, string filePath)
    {
        return consumer.FileExtensions.Contains(Path.GetExtension(filePath).TrimStart('.'));
    }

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
