// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Reconciliation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Aurena.Data.Reconciliation;

// Drains the pending-reconciliation table on an interval: each entry below the attempt cap is dispatched
// to the IReconciliationHandler for its Kind to re-derive that target; on success the entry is deleted,
// on failure its attempt count and error are recorded so it backs off and eventually parks (kept for
// diagnostics, no longer attempted). One processor serves every Kind, so a new reconcilable concern only
// needs a handler registered in DI.
internal sealed class ReconciliationProcessor : IHostedService, IDisposable
{
    private const int MaxAttempts = 5;
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(2);

    private readonly ILogger<ReconciliationProcessor> _logger;
    private readonly IServiceScopeFactory _scopeFactory;
    private CancellationTokenSource? _cts;
    private Task? _loop;

    public ReconciliationProcessor(IServiceScopeFactory scopeFactory, ILogger<ReconciliationProcessor> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public void Dispose()
    {
        _cts?.Dispose();
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _cts = new CancellationTokenSource();
        _loop = RunAsync(_cts.Token);
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_cts is null)
        {
            return;
        }

        await _cts.CancelAsync().ConfigureAwait(false);
        if (_loop is not null)
        {
            await _loop.ConfigureAwait(false);
        }
    }

    // Processes every pending entry once. Exposed so a test can drive a deterministic pass without the
    // timer. Handlers are resolved per pass so a plugin that registers one late is still picked up.
    public async Task DrainAsync(CancellationToken cancellationToken = default)
    {
        using var scope = _scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AurenaContext>();
        var handlers = scope.ServiceProvider.GetServices<IReconciliationHandler>().ToDictionary(h => h.Kind);

        var pending = await context.PendingReconciliations
            .Where(x => x.Attempts < MaxAttempts)
            .OrderBy(x => x.CreatedUtc)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        foreach (var entry in pending)
        {
            if (!handlers.TryGetValue(entry.Kind, out var handler))
            {
                // No handler registered for this Kind (e.g. a plugin not loaded this run). Leave the
                // entry untouched so a run that does have the handler can process it.
                continue;
            }

            try
            {
                await handler.ReconcileAsync(entry.TargetId, cancellationToken).ConfigureAwait(false);
                context.PendingReconciliations.Remove(entry);
            }
            catch (Exception ex)
            {
                entry.Attempts += 1;
                entry.LastAttemptUtc = DateTime.UtcNow;
                entry.LastError = ex.Message;

                // The increment that reaches the cap is the one that parks the entry: later passes skip it
                // (Attempts < MaxAttempts), so its target stays unprocessed for good. Log that transition at
                // Error so a permanent failure surfaces, rather than being buried among the per-attempt
                // warnings that look identical to a failure that will still be retried.
                if (entry.Attempts >= MaxAttempts)
                {
                    _logger.LogError(ex,
                        "Retry {Kind}/{TargetId} parked after {Attempts} failed attempts; it will no longer be retried",
                        entry.Kind, entry.TargetId, entry.Attempts);
                }
                else
                {
                    _logger.LogWarning(ex, "Retry {Kind}/{TargetId} failed (attempt {Attempts})",
                        entry.Kind, entry.TargetId, entry.Attempts);
                }
            }
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    // Parked entries (those at the attempt cap) are never reloaded by a drain, so a failure that persists
    // across restarts would otherwise leave no trace after the session that parked it. Summarise the parked
    // backlog once at startup so it stays visible — the index rows (etc.) for those targets are stale until
    // the underlying problem is fixed. Exposed for a deterministic test, like DrainAsync.
    public async Task LogParkedSummaryAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<AurenaContext>();

            var parked = await context.PendingReconciliations
                .Where(x => x.Attempts >= MaxAttempts)
                .GroupBy(x => x.Kind)
                .Select(g => new
                {
                    Kind = g.Key,
                    Count = g.Count()
                })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

            if (parked.Count == 0)
            {
                return;
            }

            _logger.LogWarning(
                "{Total} retry operation(s) parked after {MaxAttempts} failed attempts and will not be retried: {Breakdown}",
                parked.Sum(p => p.Count), MaxAttempts,
                string.Join(", ", parked.Select(p => $"{p.Kind}={p.Count}")));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to summarise parked retries");
        }
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        await LogParkedSummaryAsync(cancellationToken).ConfigureAwait(false);

        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                await DrainAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Retry processor pass failed");
            }
        } while (await SafeWaitAsync(timer, cancellationToken).ConfigureAwait(false));
    }

    private static async Task<bool> SafeWaitAsync(PeriodicTimer timer, CancellationToken cancellationToken)
    {
        try
        {
            return await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }
}