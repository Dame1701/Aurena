// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Threading;

namespace Aurena.Tests.UI;

// The frame ticker replaces the wall-clock timers that drove the progress bar and VU meter. It inherits
// the contract ResilientTicker established: a tick that throws must not stop the clock — an unguarded
// frame loop dies on the first fault and freezes whatever it animates until the app restarts.
public sealed class FrameTickerTests
{
    [Fact]
    public void Frames_KeepBeingRequested_AfterACallbackThrows()
    {
        var source = new FakeFrameSource();
        var frames = 0;
        using var ticker = new FrameTicker(
            () => source,
            _ =>
            {
                frames++;
                if (frames == 1)
                {
                    throw new InvalidOperationException("simulated frame fault");
                }
            },
            "test");

        ticker.Start();
        source.FireFrames(3);

        Assert.True(frames >= 2, $"the frame tick stopped after a throw — it fired only {frames} time(s)");
    }

    [Fact]
    public void Stop_EndsTheFrameLoop()
    {
        var source = new FakeFrameSource();
        var frames = 0;
        using var ticker = new FrameTicker(() => source, _ => frames++, "test");

        ticker.Start();
        source.FireFrames(1);
        ticker.Stop();
        source.FireFrames(3);

        // Requesting frames keeps the compositor rendering, so a stopped ticker must genuinely stop
        // asking — otherwise an idle window never settles.
        Assert.Equal(1, frames);
        Assert.False(ticker.IsRunning);
    }

    [Fact]
    public void NoFrameSource_DoesNotFault_AndResumesOnceOneAppears()
    {
        IFrameSource? source = null;
        var frames = 0;
        using var ticker = new FrameTicker(() => source, _ => frames++, "test");

        // Started before it is attached to a window — must not throw, must simply not tick.
        ticker.Start();
        Assert.Equal(0, frames);

        // Attached later: EnsureRequested picks the sequence back up.
        var real = new FakeFrameSource();
        source = real;
        ticker.EnsureRequested();
        real.FireFrames(2);

        Assert.Equal(2, frames);
    }

    [Fact]
    public void OnlyOneFrameIsRequestedAtATime()
    {
        var source = new FakeFrameSource();
        using var ticker = new FrameTicker(() => source, _ => { }, "test");

        ticker.Start();
        ticker.Start(); // redundant start
        ticker.EnsureRequested(); // and a redundant re-request

        Assert.Equal(1, source.PendingCount);
    }

    // Stands in for TopLevel.RequestAnimationFrame: single-shot registrations, fired on demand.
    private sealed class FakeFrameSource : IFrameSource
    {
        private readonly List<Action<TimeSpan>> _pending = [];
        private TimeSpan _now;

        public int PendingCount => _pending.Count;

        public void RequestFrame(Action<TimeSpan> callback)
            => _pending.Add(callback);

        public void FireFrames(int count)
        {
            for (var i = 0; i < count; i++)
            {
                var due = _pending.ToArray();
                _pending.Clear();
                _now += TimeSpan.FromMilliseconds(16);
                foreach (var callback in due)
                {
                    callback(_now);
                }
            }
        }
    }
}