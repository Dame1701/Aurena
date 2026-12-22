// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Concurrent;
using Aurena.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aurena.Tests.Infrastructure;

// WriteGatedCache fronts a singleton in-memory cache with a SemaphoreSlim gate that serialises the
// one-time lazy load, wholesale reloads, and read-modify-write mutations. These tests hammer the gate
// from many threads to pin its two guarantees: the load runs exactly once under a concurrent prime,
// and mutations never overlap each other or the load. The synchronous Get() blocking path is excluded
// on purpose — it now asserts when reached unprimed, so it is exercised only via its priming contract.
public sealed class WriteGatedCacheConcurrencyTests
{
    private const int ThreadCount = 16;
    private const int IterationsPerThread = 100;

    [Fact]
    public async Task ConcurrentGetAsync_PrimesTheCacheExactlyOnce()
    {
        // Arrange — a swarm of async readers will hit the unprimed cache together.
        var loadCount = 0;
        var cache = new WriteGatedCache<Box>(ScopeFactory(), _ =>
        {
            Interlocked.Increment(ref loadCount);
            return Task.FromResult(new Box());
        }, NullLogger.Instance);

        // Act
        var readers = Enumerable.Range(0, ThreadCount)
            .Select(_ => Task.Run(() => cache.GetAsync()))
            .ToArray();
        var snapshots = await Task.WhenAll(readers);

        // Assert — the gate let only one caller run the load, and all callers saw that one snapshot.
        Assert.Equal(1, loadCount);
        Assert.All(snapshots, snapshot => Assert.Same(snapshots[0], snapshot));
    }

    [Fact]
    public async Task ConcurrentMutate_NeverOverlaps()
    {
        // Arrange
        var cache = new WriteGatedCache<Box>(ScopeFactory(), _ => Task.FromResult(new Box()), NullLogger.Instance);
        var active = 0;
        var maxConcurrent = 0;

        // Act — many writers run read-modify-write mutations at once; the gate must serialise them.
        var writers = Enumerable.Range(0, ThreadCount).Select(_ => Task.Run(async () =>
        {
            for (var i = 0; i < IterationsPerThread; i++)
            {
                await cache.MutateAsync(async (_, _) =>
                {
                    var concurrent = Interlocked.Increment(ref active);
                    InterlockedMax(ref maxConcurrent, concurrent);
                    await Task.Yield();
                    Interlocked.Decrement(ref active);
                });
            }
        })).ToArray();
        await Task.WhenAll(writers);

        // Assert — at no point did two mutations run together.
        Assert.Equal(1, maxConcurrent);
    }

    [Fact]
    public async Task ConcurrentGetAsyncReloadAndMutate_NeverThrowsOrTearsState()
    {
        // Arrange — load hands back a fresh, internally consistent snapshot every time.
        var cache = new WriteGatedCache<Box>(ScopeFactory(),
            _ => Task.FromResult(new Box
            {
                Marker = 42
            }), NullLogger.Instance);
        var failures = new ConcurrentQueue<Exception>();

        // Act — readers, reloaders, and mutators all contend on the gate simultaneously.
        var workers = Enumerable.Range(0, ThreadCount).Select(t => Task.Run(async () =>
        {
            try
            {
                for (var i = 0; i < IterationsPerThread; i++)
                {
                    switch ((t + i) % 3)
                    {
                        case 0:
                            Assert.Equal(42, (await cache.GetAsync()).Marker);
                            break;
                        case 1:
                            await cache.ReloadAsync();
                            break;
                        default:
                            await cache.MutateAsync((_, _) => Task.CompletedTask);
                            break;
                    }
                }
            }
            catch (Exception ex)
            {
                failures.Enqueue(ex);
            }
        })).ToArray();
        await Task.WhenAll(workers);

        // Assert
        Assert.Empty(failures);
    }

    // A built provider exposes a real IServiceScopeFactory; the load delegate ignores the scope, so the
    // empty container is all these tests need.
    private static IServiceScopeFactory ScopeFactory()
        => new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();

    private static void InterlockedMax(ref int target, int value)
    {
        int seen;
        do
        {
            seen = Volatile.Read(ref target);
            if (value <= seen)
            {
                return;
            }
        } while (Interlocked.CompareExchange(ref target, value, seen) != seen);
    }

    private sealed class Box
    {
        public int Marker { get; init; }
    }
}