// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Models;

namespace Jukebox.Plugin.Jukebox;

// Holds track-bearing collections for the entries the jukebox is holding (now-playing + queue). The
// resident track stores only keep track-less summaries, and the play paths are synchronous, so each
// collection is hydrated up front and kept here until it leaves the queue — guaranteed available
// without depending on the store's bounded cache.
//
// Owns its own lock so the async hydration paths never need the caller's queue lock. JukeboxService
// computes the referenced-collection set under the queue lock and passes it in; this cache never
// reaches back into the service, so the (queue lock → cache lock) nesting can't deadlock.
internal sealed class TrackHydrationCache(IEnumerable<ITrackStore> trackStores)
{
    private readonly Dictionary<Guid, TrackCollection> _hydrated = new();
    private readonly Lock _lock = new();

    // Resolves a collection with its tracks loaded, via the async hydration seam. Does not cache —
    // the caller decides whether to keep it (see Cache).
    public async Task<TrackCollection?> HydrateAsync(Guid collectionId)
    {
        foreach (var store in trackStores)
        {
            var collection = await store.GetHydratedItemAsync(collectionId);
            if (collection is not null)
            {
                return collection;
            }
        }

        return null;
    }

    public void Cache(Guid collectionId, TrackCollection collection)
    {
        lock (_lock)
        {
            _hydrated[collectionId] = collection;
        }
    }

    // Hydrates and caches every referenced collection not already cached. Idempotent and cheap once
    // everything is cached (a no-op when nothing is missing).
    public async Task EnsureHydratedAsync(IReadOnlyCollection<Guid> referenced)
    {
        List<Guid> needed;
        lock (_lock)
        {
            needed = referenced.Where(id => !_hydrated.ContainsKey(id)).ToList();
        }

        foreach (var collectionId in needed)
        {
            var hydrated = await HydrateAsync(collectionId);
            if (hydrated is not null)
            {
                Cache(collectionId, hydrated);
            }
        }
    }

    // Resolves a queued collection (with tracks) for the synchronous play paths. Prefers the cached
    // copy captured at enqueue; falls back to the store summary.
    public TrackCollection? Resolve(Guid collectionId)
    {
        lock (_lock)
        {
            if (_hydrated.TryGetValue(collectionId, out var hydrated))
            {
                return hydrated;
            }
        }

        foreach (var store in trackStores)
        {
            var collection = store.GetItem(collectionId);
            if (collection is not null)
            {
                return collection;
            }
        }

        return null;
    }

    // Drops cached collections no longer referenced by the now-playing entry or the queue.
    public void Prune(IReadOnlySet<Guid> referenced)
    {
        lock (_lock)
        {
            var stale = _hydrated.Keys.Where(id => !referenced.Contains(id)).ToList();
            foreach (var id in stale)
            {
                _hydrated.Remove(id);
            }
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            _hydrated.Clear();
        }
    }
}