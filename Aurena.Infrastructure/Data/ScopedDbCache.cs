// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aurena.Infrastructure.Data;

// Lazy, thread-safe singleton cache over a scoped database read. Centralises the load-once / reload
// concurrency shared by the singleton services that front a table with an in-memory snapshot
// (MediaPoolService, RatingService, PlayHistoryService): a volatile snapshot for lock-free reads, a
// gate that serialises the one-time lazy load / reload / read-modify-write, and a fresh DI scope per
// database access. This is the single place that subtle locking bug could hide, instead of three.
//
// TValue is the whole snapshot (e.g. a Dictionary the caller reads lock-free). Callers either mutate
// it in place under MutateAsync — safe only if TValue tolerates concurrent reads during the mutation,
// e.g. a ConcurrentDictionary — or replace it wholesale via ReloadAsync after a separate write path.
internal sealed class ScopedDbCache<TValue>(
    IServiceScopeFactory scopeFactory,
    Func<IServiceProvider, Task<TValue>> load,
    ILogger logger)
    where TValue : class
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile TValue? _cache;

    // Lock-free fast path once primed; the first caller blocks to load. The sync prime preserves the
    // existing read-path behaviour for callers that can't be async — it is sync-over-async by design.
    public TValue Get()
    {
        if (_cache is not null)
        {
            return _cache;
        }

        _gate.Wait();
        try
        {
            if (_cache is not null)
            {
                // Primed by a startup initializer (or another caller) while we waited on the gate.
                return _cache;
            }

            WarnUnprimed();
            return _cache = LoadInScopeAsync().GetAwaiter().GetResult();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<TValue> GetAsync()
    {
        if (_cache is not null)
        {
            return _cache;
        }

        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            return _cache ??= await LoadInScopeAsync().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    // Replaces the snapshot wholesale under the gate. Use after a mutation made through a separate
    // write path (e.g. a repository + unit of work) to refresh the cached view.
    public async Task ReloadAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            _cache = await LoadInScopeAsync().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    // Runs a read-modify-write under the gate so it never overlaps another mutation or the lazy load.
    // The cache is primed first, then the mutation receives the live snapshot (to update in place) and
    // a fresh scope's provider (to do its database work).
    public async Task MutateAsync(Func<TValue, IServiceProvider, Task> mutate)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var cache = _cache ??= await LoadInScopeAsync().ConfigureAwait(false);
            using var scope = scopeFactory.CreateScope();
            await mutate(cache, scope.ServiceProvider).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<TValue> LoadInScopeAsync()
    {
        using var scope = scopeFactory.CreateScope();
        return await load(scope.ServiceProvider).ConfigureAwait(false);
    }

    // Reaching the synchronous blocking load means no startup initializer primed this cache before a
    // sync read — a registration/ordering bug, not a runtime condition. Fail loud in Debug/CI; in
    // Release log it (visible when Error logging is on) but still fall through to the self-healing lazy
    // load, so a transient prime failure recovers rather than wedging sync readers. In the common
    // missing-initializer case this fires exactly once: the load below primes the cache, after which
    // every read takes the lock-free fast path.
    private void WarnUnprimed()
    {
        logger.LogError(
            "ScopedDbCache<{Cache}> was read synchronously before being primed — add a startup " +
            "initializer that calls GetAsync/LoadAsync for it. Falling back to a blocking load.",
            typeof(TValue).Name);
        Debug.Assert(false,
            $"ScopedDbCache<{typeof(TValue).Name}> read before priming — add a startup initializer for it.");
    }
}
