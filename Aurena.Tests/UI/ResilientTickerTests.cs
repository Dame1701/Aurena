// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive.Concurrency;
using Aurena.UI.Threading;

namespace Aurena.Tests.UI;

// The VU meter's opacity (and bar decay) is advanced solely by a periodic tick. A raw
// Observable.Interval(...).Subscribe(onTick) dies permanently the first time onTick throws, which is the
// "VU bars stop completely and only a restart brings them back — not even a new track fixes it" report.
// ResilientTicker must guard each tick so one fault can't stop the clock.
public sealed class ResilientTickerTests
{
    [Fact]
    public void Tick_KeepsFiring_AfterACallbackThrows()
    {
        // Arrange — a virtual clock so ticks are deterministic; the first tick throws.
        var scheduler = new HistoricalScheduler();
        var calls = 0;
        using var _ = ResilientTicker.Start(
            TimeSpan.FromMilliseconds(33),
            scheduler,
            () =>
            {
                calls++;
                if (calls == 1)
                {
                    throw new InvalidOperationException("simulated tick fault");
                }
            },
            "test");

        // Act — advance past three tick periods.
        scheduler.AdvanceBy(TimeSpan.FromMilliseconds(100));

        // Assert — a raw Interval subscription would have died on tick #1 (calls == 1); the guarded
        // ticker must survive the fault and keep firing.
        Assert.True(calls >= 2, $"tick stopped after a throw — it fired only {calls} time(s)");
    }
}