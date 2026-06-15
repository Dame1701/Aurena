// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Retry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Aurena.Infrastructure.Retry;

// Drains the pending-retry table on an interval: each entry below the attempt cap is dispatched to the
// IRetryHandler for its Kind; on success the entry is deleted, on failure its attempt count and error are
// recorded so it backs off and eventually parks (kept for diagnostics, no longer retried). One processor
// serves every Kind, so a new retryable operation only needs a handler registered in DI.
internal sealed class RetryProcessor : IHostedService, IDisposable
{
    private const int MaxAttempts = 5;
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(2);

    private readonly ILogger<RetryProcessor> _logger;
    private readonly IServiceScopeFactory _scopeFactory;
    private CancellationTokenSource? _cts;
    private Task? _loop;

    public RetryProcessor(IServiceScopeFactory scopeFactory, ILogger<RetryProcessor> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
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

    public void Dispose() => _cts?.Dispose();

    // Processes every pending entry once. Exposed so a test can drive a deterministic pass without the
    // timer. Handlers are resolved per pass so a plugin that registers one late is still picked up.
    public async Task DrainAsync(CancellationToken cancellationToken = default)
    {
        using var scope = _scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AurenaContext>();
        var handlers = scope.ServiceProvider.GetServices<IRetryHandler>().ToDictionary(h => h.Kind);

        var pending = await context.PendingRetries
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
                await handler.RetryAsync(entry.TargetId, cancellationToken).ConfigureAwait(false);
                context.PendingRetries.Remove(entry);
            }
            catch (Exception ex)
            {
                entry.Attempts += 1;
                entry.LastAttemptUtc = DateTime.UtcNow;
                entry.LastError = ex.Message;
                _logger.LogWarning(ex, "Retry {Kind}/{TargetId} failed (attempt {Attempts})",
                    entry.Kind, entry.TargetId, entry.Attempts);
            }
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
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
