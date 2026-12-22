// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive.Concurrency;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using Serilog;

namespace Aurena.UI.Threading;

internal static class ResilientTicker
{
    /// <summary>
    ///     A periodic tick that cannot be silently killed. Two independent failure modes are guarded:
    ///     <list type="bullet">
    ///         <item>
    ///             A <b>throwing callback</b>. A raw <c>Observable.Interval(...).Subscribe(onTick)</c>
    ///             terminates permanently the first time <paramref name="onTick" /> throws — the auto-observer's
    ///             <c>OnError</c> tears the sequence down. Here every tick is guarded, so one bad tick logs and
    ///             the next tick still fires.
    ///         </item>
    ///         <item>
    ///             A <b>sequence-level teardown</b> (the interval's own <c>OnError</c>/<c>OnCompleted</c>, e.g. a
    ///             scheduler fault) — the path the <c>onTick</c> guard cannot see. Left unhandled it stops the
    ///             clock for the rest of the session with nothing in the log, which is the "UI state advanced
    ///             only by the tick freezes and only a restart recovers it" report. Here it is logged (so the
    ///             cause is finally provable) and resubscribed (the scheduler survives an Rx teardown, so a
    ///             fresh interval ticks again).
    ///         </item>
    ///     </list>
    /// </summary>
    public static IDisposable Start(TimeSpan period, IScheduler scheduler, Action onTick, string description)
    {
        var subscription = new SerialDisposable();

        void Subscribe()
        {
            subscription.Disposable = Observable.Interval(period, scheduler).Subscribe(
                _ =>
                {
                    try
                    {
                        onTick();
                    }
                    catch (Exception ex)
                    {
                        Log.Error(ex,
                            "Resilient tick '{Description}' callback threw — swallowed to keep the tick alive",
                            description);
                    }
                },
                ex =>
                {
                    Log.Error(ex,
                        "Resilient tick '{Description}' sequence errored — resubscribing to keep the tick alive",
                        description);
                    Subscribe();
                },
                () =>
                {
                    // Observable.Interval never completes on its own; a completion means something stopped it.
                    Log.Warning(
                        "Resilient tick '{Description}' sequence completed unexpectedly — resubscribing", description);
                    Subscribe();
                });
        }

        Subscribe();
        return subscription;
    }
}