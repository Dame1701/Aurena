// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Diagnostics;
using Aurena.Core.Services.RateLimiting;

namespace Aurena.Tests.Core.RateLimiting;

// MinIntervalRateLimiter exists so multiple callers can share one host's request budget: calls run one
// at a time, spaced by at least the configured interval. These tests pin that observable behaviour —
// pacing, serialisation, result/exception passthrough and cancellation — through ExecuteAsync alone.
// Spacing is asserted as a lower bound (Task.Delay never returns meaningfully early), with a small
// downward tolerance so timer granularity on a busy CI box can't make a genuinely-throttled call fail.
public sealed class MinIntervalRateLimiterTests
{
    private const int Tolerance = 50;

    [Fact]
    public async Task ExecuteAsync_firstCall_runsWithoutWaiting()
    {
        var limiter = new MinIntervalRateLimiter(TimeSpan.FromSeconds(10));

        var sw = Stopwatch.StartNew();
        await limiter.ExecuteAsync(_ => Task.FromResult(0));
        sw.Stop();

        Assert.True(sw.ElapsedMilliseconds < 500,
            $"first call should not wait for the interval, took {sw.ElapsedMilliseconds}ms");
    }

    [Fact]
    public async Task ExecuteAsync_consecutiveCalls_areSpacedByAtLeastTheInterval()
    {
        var interval = TimeSpan.FromMilliseconds(250);
        var limiter = new MinIntervalRateLimiter(interval);
        var starts = new List<long>();
        var sw = Stopwatch.StartNew();

        await limiter.ExecuteAsync(_ => Record(starts, sw));
        await limiter.ExecuteAsync(_ => Record(starts, sw));

        Assert.True(starts[1] - starts[0] >= interval.TotalMilliseconds - Tolerance,
            $"second call started after only {starts[1] - starts[0]}ms");
    }

    [Fact]
    public async Task ExecuteAsync_zeroInterval_doesNotThrottle()
    {
        var limiter = new MinIntervalRateLimiter(TimeSpan.Zero);

        var sw = Stopwatch.StartNew();
        for (var i = 0; i < 5; i++)
        {
            await limiter.ExecuteAsync(_ => Task.FromResult(0));
        }

        sw.Stop();
        Assert.True(sw.ElapsedMilliseconds < 200, $"five unthrottled calls took {sw.ElapsedMilliseconds}ms");
    }

    [Fact]
    public async Task ExecuteAsync_afterActionThrows_stillSpacesTheNextCall()
    {
        var interval = TimeSpan.FromMilliseconds(250);
        var limiter = new MinIntervalRateLimiter(interval);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            limiter.ExecuteAsync<int>(_ => throw new InvalidOperationException()));

        var sw = Stopwatch.StartNew();
        await limiter.ExecuteAsync(_ => Task.FromResult(0));
        sw.Stop();

        Assert.True(sw.ElapsedMilliseconds >= interval.TotalMilliseconds - Tolerance,
            $"call after a thrown action was not spaced, took {sw.ElapsedMilliseconds}ms");
    }

    [Fact]
    public async Task ExecuteAsync_returnsTheActionResult()
    {
        var limiter = new MinIntervalRateLimiter(TimeSpan.Zero);

        var result = await limiter.ExecuteAsync(_ => Task.FromResult("payload"));

        Assert.Equal("payload", result);
    }

    [Fact]
    public async Task ExecuteAsync_serialisesCalls_secondWaitsForTheFirstToFinish()
    {
        var limiter = new MinIntervalRateLimiter(TimeSpan.Zero);
        var firstRunning = new TaskCompletionSource();
        var releaseFirst = new TaskCompletionSource();
        var secondStarted = false;

        var first = limiter.ExecuteAsync(async _ =>
        {
            firstRunning.SetResult();
            await releaseFirst.Task;
            return 0;
        });
        await firstRunning.Task;

        var second = limiter.ExecuteAsync(_ =>
        {
            secondStarted = true;
            return Task.FromResult(0);
        });

        await Task.Delay(50);
        Assert.False(secondStarted, "second call ran while the first still held the limiter");

        releaseFirst.SetResult();
        await Task.WhenAll(first, second);
        Assert.True(secondStarted);
    }

    [Fact]
    public async Task ExecuteAsync_cancelledToken_cancelsThePacedWait()
    {
        var limiter = new MinIntervalRateLimiter(TimeSpan.FromSeconds(10));
        await limiter.ExecuteAsync(_ => Task.FromResult(0)); // prime the interval

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAsync<TaskCanceledException>(() =>
            limiter.ExecuteAsync(_ => Task.FromResult(0), cts.Token));
    }

    private static Task<int> Record(List<long> starts, Stopwatch sw)
    {
        starts.Add(sw.ElapsedMilliseconds);
        return Task.FromResult(0);
    }
}