// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Diagnostics;
using Microsoft.Extensions.Hosting;
using Serilog;

namespace Aurena;

/// <summary>What became of each service asked to stop. Names only — this is for the log, not for branching.</summary>
internal sealed record HostedServiceStopReport(
    IReadOnlyList<string> Stopped,
    IReadOnlyList<string> Unfinished,
    IReadOnlyList<string> Faulted);

/// <summary>
///     Stops the running <see cref="IHostedService" />s on the way out, in reverse start order, without
///     letting any of them hold the quit open.
///     <para>
///         <b>Why this exists.</b> Start-up starts them and nothing ever stopped them, so every
///         <c>StopAsync</c> body in the app was dead code — including the ones written to flush state on a
///         clean exit. Their own comments assumed an orderly shutdown that never happened, which made every
///         quit behave, to them, like a hard crash.
///     </para>
///     <para>
///         Knows nothing but the interface: no service is named here, none is special-cased, and adding or
///         removing one changes nothing. A service that wants to do something on the way out says so by
///         implementing <see cref="IHostedService.StopAsync" />, the same contract it already implements to
///         start.
///     </para>
/// </summary>
internal static class HostedServiceShutdown
{
    /// <summary>
    ///     Asks each service to stop, newest first, and gives up on any that will not.
    ///     <para>
    ///         Two limits rather than one, because they answer different questions.
    ///         <paramref name="perService" /> stops a single service that will never return from costing
    ///         the whole quit — the ones after it still get asked, which matters because the service with
    ///         real state to flush may well be behind it. <paramref name="budget" /> is the promise to the
    ///         user: however many misbehave, quitting still ends.
    ///     </para>
    /// </summary>
    internal static async Task<HostedServiceStopReport> StopAllAsync(
        IEnumerable<IHostedService> startedInOrder,
        TimeSpan perService,
        TimeSpan budget)
    {
        List<string> stopped = [];
        List<string> unfinished = [];
        List<string> faulted = [];

        // Reverse start order, the same way a host does it: whatever started last may be leaning on
        // something that started earlier, so it gets to let go first.
        var toStop = startedInOrder.Reverse().ToList();
        var elapsed = Stopwatch.StartNew();

        foreach (var service in toStop)
        {
            var name = service.GetType().Name;
            var remaining = budget - elapsed.Elapsed;

            if (remaining <= TimeSpan.Zero)
            {
                unfinished.Add(name);
                continue;
            }

            var slice = remaining < perService ? remaining : perService;
            using var deadline = new CancellationTokenSource(slice);

            Task stopping;
            try
            {
                stopping = service.StopAsync(deadline.Token);
            }
            catch (Exception ex)
            {
                // Threw before returning a task at all.
                Log.Logger.Error(ex, "Shutdown: {Name} failed to stop", name);
                faulted.Add(name);
                continue;
            }

            try
            {
                // The token asks; this enforces. StopAsync is free to ignore the token it was handed —
                // one in this app does not even take one — so the wait, not the service, is what has to
                // be bounded.
                await stopping.WaitAsync(deadline.Token);
                stopped.Add(name);
            }
            catch (OperationCanceledException) when (deadline.IsCancellationRequested)
            {
                Log.Logger.Warning("Shutdown: {Name} did not stop within {Slice} ms — leaving it",
                    name, (int)slice.TotalMilliseconds);
                unfinished.Add(name);
                Abandon(stopping);
            }
            catch (Exception ex)
            {
                Log.Logger.Error(ex, "Shutdown: {Name} failed to stop", name);
                faulted.Add(name);
            }
        }

        return new HostedServiceStopReport(stopped, unfinished, faulted);
    }

    // Left running, not cancelled: whatever it does next, its outcome must not resurface as an unobserved
    // task exception logged against a shutdown that stopped waiting for it.
    private static void Abandon(Task task)
        => _ = task.ContinueWith(
            static faultedTask => _ = faultedTask.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
}
