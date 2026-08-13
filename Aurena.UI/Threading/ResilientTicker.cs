// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Reactive.Concurrency;
using System.Reactive.Linq;
using Serilog;

namespace Aurena.UI.Threading;

internal static class ResilientTicker
{
    /// <summary>
    ///     A periodic tick that cannot be killed by a throwing callback. A raw
    ///     <c>Observable.Interval(...).Subscribe(onTick)</c> terminates <b>permanently</b> the first time
    ///     <paramref name="onTick" /> throws — the auto-observer's <c>OnError</c> tears the whole sequence
    ///     down, so no further ticks ever fire and any UI state advanced only by the tick freezes for the
    ///     rest of the session (restart-only recovery). Here every tick is guarded, so one bad tick logs
    ///     and the next tick still fires.
    /// </summary>
    public static IDisposable Start(TimeSpan period, IScheduler scheduler, Action onTick, string description)
        => Observable.Interval(period, scheduler).Subscribe(_ =>
        {
            try
            {
                onTick();
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Resilient tick '{Description}' threw — swallowed to keep the tick alive", description);
            }
        });
}
