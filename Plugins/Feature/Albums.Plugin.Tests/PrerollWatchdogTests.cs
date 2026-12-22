// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Diagnostics;
using Albums.Plugin.Engine;

namespace Albums.Plugin.Tests;

// The pipeline is stood in for by the two callbacks: a stalled one is simply one that never reports Prerolled.
public sealed class PrerollWatchdogTests
{
    [Fact]
    public void A_preroll_in_time_is_never_retried()
    {
        // Arrange
        var restarts = 0;
        var gaveUp = false;
        using var watchdog = new PrerollWatchdog(TestData.Patience, () => restarts++, () => gaveUp = true);

        // Act
        watchdog.Arm();
        watchdog.Prerolled();
        Thread.Sleep(TestData.Patience * 4);

        // Assert
        Assert.Equal(0, restarts);
        Assert.False(gaveUp);
    }

    [Fact]
    public void A_stalled_preroll_that_succeeds_on_the_retry_is_not_reported()
    {
        // Arrange
        var restarts = 0;
        var gaveUp = false;
        PrerollWatchdog? watchdog = null;
        watchdog = new PrerollWatchdog(TestData.Patience, () =>
        {
            restarts++;
            watchdog?.Prerolled();
        }, () => gaveUp = true);

        // Act
        using (watchdog)
        {
            watchdog.Arm();
            Thread.Sleep(TestData.Patience * 4);
        }

        // Assert
        Assert.Equal(1, restarts);
        Assert.False(gaveUp);
    }

    [Fact]
    public void A_preroll_that_stalls_twice_is_retried_once_then_reported()
    {
        // Arrange
        var restarts = 0;
        var stopwatch = new Stopwatch();
        using var gaveUp = new ManualResetEventSlim();
        using var watchdog = new PrerollWatchdog(TestData.Patience, () => restarts++, gaveUp.Set);

        // Act
        stopwatch.Start();
        watchdog.Arm();
        var reported = gaveUp.Wait(TestData.Patience * 10);
        stopwatch.Stop();

        // Assert
        Assert.True(reported);
        Assert.Equal(1, restarts);
        Assert.True(stopwatch.Elapsed >= TestData.Patience * 2 - TestData.TimerSlack,
            $"Reported after {stopwatch.Elapsed.TotalMilliseconds:0} ms, before the retry had its own full patience");
    }

    [Fact]
    public void Asking_again_while_already_waiting_does_not_extend_the_deadline()
    {
        // Arrange
        var restarts = 0;
        using var restarted = new ManualResetEventSlim();
        using var watchdog = new PrerollWatchdog(TestData.Patience, () =>
        {
            restarts++;
            restarted.Set();
        }, () => { });

        // Act
        watchdog.Arm();
        Thread.Sleep(TestData.Patience / 2);
        watchdog.Arm();
        var retried = restarted.Wait(TestData.Patience * 10);

        // Assert
        Assert.True(retried);
        Assert.Equal(1, restarts);
    }

    [Fact]
    public void Nothing_fires_once_disposed()
    {
        // Arrange
        var restarts = 0;
        var gaveUp = false;
        var watchdog = new PrerollWatchdog(TestData.Patience, () => restarts++, () => gaveUp = true);
        watchdog.Arm();

        // Act
        watchdog.Dispose();
        Thread.Sleep(TestData.Patience * 4);

        // Assert
        Assert.Equal(0, restarts);
        Assert.False(gaveUp);
    }

    private static class TestData
    {
        public static readonly TimeSpan Patience = TimeSpan.FromMilliseconds(150);
        public static readonly TimeSpan TimerSlack = TimeSpan.FromMilliseconds(20);
    }
}
