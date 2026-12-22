// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Diagnostics;
using Microsoft.Extensions.Hosting;

namespace Aurena.Tests.Services;

// Stopping the background services on the way out. The interesting cases are all failure cases: the point
// of the two limits is that no service, however badly behaved, can turn quitting into hanging.
public sealed class HostedServiceShutdownTests
{
    private static readonly TimeSpan PerService = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(2);

    [Fact]
    public async Task Stops_every_service()
    {
        var first = new RecordingService("first");
        var second = new RecordingService("second");

        var report = await HostedServiceShutdown.StopAllAsync([first, second], PerService, Budget);

        Assert.True(first.Stopped);
        Assert.True(second.Stopped);
        Assert.Equal(2, report.Stopped.Count);
        Assert.Empty(report.Unfinished);
        Assert.Empty(report.Faulted);
    }

    [Fact]
    public async Task Stops_in_reverse_start_order()
    {
        // Whatever started last may be leaning on something that started earlier, so it lets go first.
        List<string> order = [];
        var first = new RecordingService("first", order);
        var second = new RecordingService("second", order);
        var third = new RecordingService("third", order);

        await HostedServiceShutdown.StopAllAsync([first, second, third], PerService, Budget);

        Assert.Equal(["third", "second", "first"], order);
    }

    [Fact]
    public async Task A_service_that_never_stops_is_left_behind_rather_than_waited_on()
    {
        var hung = new NeverStopsService();

        var elapsed = Stopwatch.StartNew();
        var report = await HostedServiceShutdown.StopAllAsync([hung], PerService, Budget);
        elapsed.Stop();

        Assert.Equal([nameof(NeverStopsService)], report.Unfinished);
        Assert.Empty(report.Stopped);

        // Bounded by the per-service limit, not by the service.
        Assert.True(elapsed.Elapsed < Budget, $"waited {elapsed.ElapsedMilliseconds} ms");
    }

    [Fact]
    public async Task A_service_that_never_stops_does_not_starve_the_ones_behind_it()
    {
        // The reason the per-service limit exists at all. Stopping is newest-first, so the service with
        // real state to write down is very often *behind* whichever one is wedged — if one hang consumed
        // the whole budget, that state would be the thing lost.
        var mustStillBeAsked = new RecordingService("persists-its-queue");
        var hung = new NeverStopsService();

        var report = await HostedServiceShutdown.StopAllAsync(
            [mustStillBeAsked, hung], PerService, Budget);

        Assert.True(mustStillBeAsked.Stopped);
        Assert.Equal([nameof(RecordingService)], report.Stopped);
        Assert.Equal([nameof(NeverStopsService)], report.Unfinished);
    }

    [Fact]
    public async Task A_service_that_throws_does_not_stop_the_others()
    {
        var after = new RecordingService("after");
        var thrower = new ThrowingService();

        var report = await HostedServiceShutdown.StopAllAsync([after, thrower], PerService, Budget);

        Assert.True(after.Stopped);
        Assert.Equal([nameof(ThrowingService)], report.Faulted);
        Assert.Equal([nameof(RecordingService)], report.Stopped);
    }

    [Fact]
    public async Task A_service_that_throws_synchronously_is_treated_the_same()
    {
        var after = new RecordingService("after");
        var thrower = new SynchronouslyThrowingService();

        var report = await HostedServiceShutdown.StopAllAsync([after, thrower], PerService, Budget);

        Assert.True(after.Stopped);
        Assert.Equal([nameof(SynchronouslyThrowingService)], report.Faulted);
    }

    [Fact]
    public async Task The_total_budget_caps_a_whole_crowd_of_bad_ones()
    {
        // Ten services that each eat their full slice would be 2s at 200ms each; the budget is what
        // stops the per-service limit from being multiplied by however many services exist.
        IHostedService[] hung = [.. Enumerable.Range(0, 10).Select(_ => new NeverStopsService())];
        var budget = TimeSpan.FromMilliseconds(500);

        var elapsed = Stopwatch.StartNew();
        var report = await HostedServiceShutdown.StopAllAsync(hung, PerService, budget);
        elapsed.Stop();

        Assert.Equal(10, report.Unfinished.Count);

        // Generous margin — this asserts the cap exists, not the scheduler's precision.
        Assert.True(elapsed.Elapsed < budget + TimeSpan.FromMilliseconds(600),
            $"took {elapsed.ElapsedMilliseconds} ms against a {budget.TotalMilliseconds} ms budget");
    }

    [Fact]
    public async Task Stopping_nothing_is_fine()
    {
        var report = await HostedServiceShutdown.StopAllAsync([], PerService, Budget);

        Assert.Empty(report.Stopped);
        Assert.Empty(report.Unfinished);
        Assert.Empty(report.Faulted);
    }

    private sealed class RecordingService(string name, List<string>? order = null) : IHostedService
    {
        public bool Stopped { get; private set; }

        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken)
        {
            Stopped = true;
            order?.Add(name);
            return Task.CompletedTask;
        }
    }

    // Ignores the token it is handed, which is the case the wait has to survive: one real service's
    // StopAsync does not even accept one.
    private sealed class NeverStopsService : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken) => new TaskCompletionSource().Task;
    }

    private sealed class ThrowingService : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken)
            => Task.FromException(new InvalidOperationException("no"));
    }

    private sealed class SynchronouslyThrowingService : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken) => throw new InvalidOperationException("no");
    }
}
