// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Diagnostics;
using Aurena.Core.Services.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aurena.Tests.Core.RateLimiting;

// The registry's job is to coordinate independent callers by key: everyone asking for the same key shares
// one budget, different keys don't interfere, duplicate registrations settle on the safest interval, and
// an unknown key simply isn't throttled. Tests exercise the real registration path (AddRateLimiter -> DI
// -> resolve IRateLimiterRegistry) and assert the *effect* on pacing, never object identity.
public sealed class RateLimiterRegistryTests
{
    private const int Tolerance = 50;

    [Fact]
    public async Task Get_sameKeyResolvedTwice_sharesOneBudget()
    {
        var interval = TimeSpan.FromMilliseconds(250);
        var registry = BuildRegistry(new RateLimiterRegistration("host", interval));

        // Two separate look-ups, as two cooperating callers would do.
        var callerA = registry.Get("host");
        var callerB = registry.Get("host");

        var starts = new List<long>();
        var sw = Stopwatch.StartNew();
        await callerA.ExecuteAsync(_ => Record(starts, sw));
        await callerB.ExecuteAsync(_ => Record(starts, sw));

        Assert.True(starts[1] - starts[0] >= interval.TotalMilliseconds - Tolerance,
            $"callers on the same key were not spaced, gap was {starts[1] - starts[0]}ms");
    }

    [Fact]
    public async Task Get_concurrentCallersOnSameKey_areSerialisedAndSpaced()
    {
        // Models three independent parts of the app (e.g. metadata, artwork, disc lookup) all hitting the
        // same host at once. They must not overlap and must each be spaced by the interval.
        var interval = TimeSpan.FromMilliseconds(200);
        var registry = BuildRegistry(new RateLimiterRegistration("musicbrainz", interval));

        var inFlight = 0;
        var maxInFlight = 0;
        var starts = new List<long>();
        var gate = new object();
        var sw = Stopwatch.StartNew();

        async Task Caller()
        {
            // Each caller resolves the limiter independently, as separate call sites do.
            await registry.Get("musicbrainz").ExecuteAsync(async _ =>
            {
                lock (gate)
                {
                    inFlight++;
                    maxInFlight = Math.Max(maxInFlight, inFlight);
                    starts.Add(sw.ElapsedMilliseconds);
                }

                await Task.Delay(20); // simulate an in-flight request

                lock (gate)
                {
                    inFlight--;
                }

                return 0;
            });
        }

        await Task.WhenAll(Caller(), Caller(), Caller());

        Assert.Equal(1, maxInFlight); // never more than one request to the host at a time

        starts.Sort();
        for (var i = 1; i < starts.Count; i++)
        {
            Assert.True(starts[i] - starts[i - 1] >= interval.TotalMilliseconds - Tolerance,
                $"concurrent calls were not spaced: gap {i} was {starts[i] - starts[i - 1]}ms");
        }
    }

    [Fact]
    public async Task Get_differentKeys_doNotBlockEachOther()
    {
        var registry = BuildRegistry(
            new RateLimiterRegistration("a", TimeSpan.FromSeconds(10)),
            new RateLimiterRegistration("b", TimeSpan.FromSeconds(10)));

        // Each key's first call is immediate; if they shared a budget the second would wait ~10s.
        var sw = Stopwatch.StartNew();
        await registry.Get("a").ExecuteAsync(_ => Task.FromResult(0));
        await registry.Get("b").ExecuteAsync(_ => Task.FromResult(0));
        sw.Stop();

        Assert.True(sw.ElapsedMilliseconds < 1000,
            $"independent keys blocked each other, took {sw.ElapsedMilliseconds}ms");
    }

    [Fact]
    public async Task Get_duplicateRegistrations_useTheLongestInterval()
    {
        // Mirrors two plugins registering the same host with different ideas of its limit.
        var registry = BuildRegistry(
            new RateLimiterRegistration("host", TimeSpan.FromMilliseconds(50)),
            new RateLimiterRegistration("host", TimeSpan.FromMilliseconds(300)));

        var limiter = registry.Get("host");
        var starts = new List<long>();
        var sw = Stopwatch.StartNew();
        await limiter.ExecuteAsync(_ => Record(starts, sw));
        await limiter.ExecuteAsync(_ => Record(starts, sw));

        Assert.True(starts[1] - starts[0] >= 300 - Tolerance,
            $"coalesced limiter used a shorter interval than the longest registered, gap was {starts[1] - starts[0]}ms");
    }

    [Fact]
    public async Task Get_unregisteredKey_doesNotThrottle()
    {
        var registry = BuildRegistry(new RateLimiterRegistration("known", TimeSpan.FromSeconds(10)));

        var limiter = registry.Get("never-registered");
        var sw = Stopwatch.StartNew();
        for (var i = 0; i < 3; i++)
        {
            await limiter.ExecuteAsync(_ => Task.FromResult(0));
        }

        sw.Stop();
        Assert.True(sw.ElapsedMilliseconds < 500,
            $"unknown key was throttled, took {sw.ElapsedMilliseconds}ms");
    }

    private static IRateLimiterRegistry BuildRegistry(params RateLimiterRegistration[] registrations)
    {
        var services = new ServiceCollection();
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        foreach (var registration in registrations)
        {
            services.AddRateLimiter(registration);
        }

        return services.BuildServiceProvider().GetRequiredService<IRateLimiterRegistry>();
    }

    private static Task<int> Record(List<long> starts, Stopwatch sw)
    {
        starts.Add(sw.ElapsedMilliseconds);
        return Task.FromResult(0);
    }
}