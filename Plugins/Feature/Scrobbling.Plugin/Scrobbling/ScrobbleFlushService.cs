// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.MessageBus;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Scrobbling.Plugin.Data.Models;
using Scrobbling.Plugin.Data.Repository;
using Scrobbling.Plugin.Events;

namespace Scrobbling.Plugin.Scrobbling;

/// <summary>
///     Drains the durable scrobble outbox to the service on a slow poll. This is the only place network
///     I/O happens: the eligibility tracker just enqueues, so a listen is safe the moment it counts and
///     goes up whenever the service is reachable — including after an outage or a relaunch, oldest first.
/// </summary>
internal sealed class ScrobbleFlushService(
    IServiceScopeFactory scopeFactory,
    IEnumerable<IScrobbler> scrobblers,
    IMemoryMessageBus messageBus,
    TimeProvider timeProvider,
    ILogger<ScrobbleFlushService> logger) : IHostedService
{
    // A backlog after a long outage drains in a few batches rather than one row per poll.
    private const int BatchSize = 50;

    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(30);

    private readonly IReadOnlyList<IScrobbler> _scrobblers = scrobblers.ToList();
    private readonly CancellationTokenSource _stopping = new();
    private DateTime? _lastSuccessUtc;
    private Task? _loop;
    private IDisposable? _statusRequestSubscription;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        // The settings panel asks for the current status when it opens, so it can show the last-scrobbled
        // time immediately rather than waiting for the next poll.
        _statusRequestSubscription = messageBus.SubscribeAsync<ScrobbleStatusRequestedEvent>(OnStatusRequestedAsync);
        _loop = Task.Run(() => RunLoopAsync(_stopping.Token), CancellationToken.None);
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        _statusRequestSubscription?.Dispose();
        await _stopping.CancelAsync();
        if (_loop is not null)
        {
            await _loop.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task OnStatusRequestedAsync(ScrobbleStatusRequestedEvent _)
    {
        using var scope = scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ScrobbleContext>();
        var pending = await context.PendingListens.CountAsync(_stopping.Token);
        messageBus.Publish(new ScrobbleFlushStatusEvent(pending, _lastSuccessUtc));
    }

    private async Task RunLoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(PollInterval);
        try
        {
            do
            {
                try
                {
                    await FlushDueAsync(ct);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Scrobble flush pass failed.");
                }
            } while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false));
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown — the wait was cancelled by StopAsync.
        }
    }

    /// <summary>
    ///     Drains each active destination's due rows independently, oldest first: accepted rows are dropped,
    ///     permanently-rejected rows dead-lettered (dropped with a warning), and the first transient failure
    ///     for a destination ends that destination's pass — the failed row is backed off, its remaining rows
    ///     wait for the next poll, and the other destinations still drain. Returns the total submitted.
    /// </summary>
    internal async Task<int> FlushDueAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ScrobbleContext>();
        var now = timeProvider.GetUtcNow().UtcDateTime;

        var submitted = 0;
        var touched = false;
        foreach (var scrobbler in _scrobblers.Where(s => s.IsActive))
        {
            var (targetSubmitted, hadWork) = await DrainTargetAsync(context, scrobbler, now, ct);
            submitted += targetSubmitted;
            touched |= hadWork;
        }

        await context.SaveChangesAsync(ct);

        if (submitted > 0)
        {
            _lastSuccessUtc = now;
        }

        // Only broadcast status when this pass actually did something — a poll that found nothing due must
        // stay silent (the settings panel pulls current status on open via OnStatusRequestedAsync instead).
        if (touched)
        {
            await PublishStatusAsync(context, ct);
        }

        return submitted;
    }

    private async Task<(int Submitted, bool HadWork)> DrainTargetAsync(ScrobbleContext context,
        IScrobbler scrobbler, DateTime now, CancellationToken ct)
    {
        var due = await context.PendingListens
            .Where(p => p.Target == scrobbler.Target && (p.NextAttemptUtc == null || p.NextAttemptUtc <= now))
            .OrderBy(p => p.Id)
            .Take(BatchSize)
            .ToListAsync(ct);

        if (due.Count == 0)
        {
            return (0, false);
        }

        logger.LogInformation("Flushing {Count} pending listen(s) to {Target}.", due.Count, scrobbler.Target);

        var submitted = 0;
        foreach (var row in due)
        {
            var result = await scrobbler.SubmitListenAsync(ToListen(row), ct);
            if (result == ScrobbleResult.Submitted)
            {
                logger.LogInformation("Scrobbled to {Target}: {Track} — {Artist}.", scrobbler.Target,
                    row.TrackName, row.ArtistName);
                context.PendingListens.Remove(row);
                submitted++;
            }
            else if (result == ScrobbleResult.PermanentFailure)
            {
                logger.LogWarning("Dropping a listen {Target} permanently rejected: {Track} — {Artist}.",
                    scrobbler.Target, row.TrackName, row.ArtistName);
                context.PendingListens.Remove(row);
            }
            else
            {
                // Destination unreachable: back this row off and stop draining it — its remaining rows wait
                // for the next poll, but other destinations still get their turn.
                row.AttemptCount++;
                row.NextAttemptUtc = now + BackoffFor(row.AttemptCount);
                break;
            }
        }

        return (submitted, true);
    }

    private async Task PublishStatusAsync(ScrobbleContext context, CancellationToken ct)
    {
        var pending = await context.PendingListens.CountAsync(ct);
        messageBus.Publish(new ScrobbleFlushStatusEvent(pending, _lastSuccessUtc));
    }

    private static Listen ToListen(PendingListen row)
        => new(row.TrackName, row.ArtistName, row.ReleaseName, TimeSpan.FromTicks(row.DurationTicks),
            row.ListenedAtUtc);

    // 30s, 1m, 2m, 4m … capped at 15 minutes, so an extended outage retries sparingly.
    private static TimeSpan BackoffFor(int attemptCount)
    {
        var seconds = Math.Min(30.0 * Math.Pow(2, Math.Max(0, attemptCount - 1)), 900);
        return TimeSpan.FromSeconds(seconds);
    }
}