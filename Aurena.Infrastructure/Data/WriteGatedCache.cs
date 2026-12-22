// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aurena.Infrastructure.Data;

// Lazy, thread-safe in-memory cache of DB-backed data, kept current for its owning singleton service.
// A SemaphoreSlim gate serialises the writers — the one-time lazy load, wholesale reloads, and
// read-modify-write mutations — while readers run lock-free off a volatile field; each DB access opens
// its own DI scope. Centralises the load-once / reload / gate concurrency shared by the singleton
// services that front a table with an in-memory view (MediaPoolService, RatingService,
// PlayHistoryService): the single place that subtle locking bug could hide, instead of three.
//
// TValue is the whole cached value (e.g. a Dictionary the caller reads lock-free). Callers either mutate
// it in place under MutateAsync — safe only if TValue tolerates concurrent reads during the mutation,
// e.g. a ConcurrentDictionary — or replace it wholesale via ReloadAsync after a separate write path.
public sealed class WriteGatedCache<TValue>(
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
            // Run the load on the pool, off this (possibly UI-thread) caller, so the blocking wait
            // can't deadlock against a captured synchronization context — the sync read path is thus
            // self-contained and does not rely on ConfigureAwait(false) further down the load chain.
            return _cache = Task.Run(LoadInScopeAsync).GetAwaiter().GetResult();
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

        await _gate.WaitAsync();
        try
        {
            // Double-checked under the gate. Kept as a separate read and write rather than a compound
            // ??= so the volatile field never takes a read-modify-write: mutual exclusion (the gate),
            // not volatility, is what makes this atomic. volatile is only for the lock-free reader above.
            if (_cache is null)
            {
                _cache = await LoadInScopeAsync();
            }

            return _cache;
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
        await _gate.WaitAsync();
        try
        {
            _cache = await LoadInScopeAsync();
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
        await _gate.WaitAsync();
        try
        {
            if (_cache is null)
            {
                _cache = await LoadInScopeAsync();
            }

            var cache = _cache;
            using var scope = scopeFactory.CreateScope();
            await mutate(cache, scope.ServiceProvider);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<TValue> LoadInScopeAsync()
    {
        using var scope = scopeFactory.CreateScope();
        return await load(scope.ServiceProvider);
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
            "WriteGatedCache<{Cache}> was read synchronously before being primed — add a startup " +
            "initializer that calls GetAsync/LoadAsync for it. Falling back to a blocking load",
            typeof(TValue).Name);
        Debug.Assert(false,
            $"WriteGatedCache<{typeof(TValue).Name}> read before priming — add a startup initializer for it.");
    }
}