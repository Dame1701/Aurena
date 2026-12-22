// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Repository;
using Albums.Plugin.Events;
using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Microsoft.Extensions.DependencyInjection;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Tracks;

internal sealed class AlbumTrackStore : ITrackStore
{
    // Bound on hydrated (track-bearing) albums kept resident. Generous vs. the handful of albums in
    // active use across desktop/web/jukebox, small enough that the track graphs never dominate.
    private const int MaxHydratedAlbums = 64;

    // Resident track-less summaries (header/artwork), kept current by the library events.
    private readonly Dictionary<Guid, Models.AlbumSnapshot> _albums = new();

    // On-demand hydrated albums (with tracks), LRU-bounded. Shared hydration cache for every
    // consumer that needs tracks: album open, web/remote, jukebox, Subsonic.
    private readonly Dictionary<Guid, HydratedAlbum> _hydrated = new();

    // Bumped each time an album's hydrated copy is invalidated by an event. A hydration that began before the
    // bump read the album before that change, so it must not be cached.
    private readonly Dictionary<Guid, int> _generations = new();

    private readonly IMediaPoolService _mediaPoolService;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly Lock _sync = new();
    private long _accessSeq;

    public AlbumTrackStore(
        IMemoryMessageBus messageBus,
        IMediaPoolService mediaPoolService,
        IServiceScopeFactory scopeFactory)
    {
        _mediaPoolService = mediaPoolService;
        _scopeFactory = scopeFactory;

        messageBus.Subscribe<AlbumGridBatchLoadedEvent>(e =>
        {
            lock (_sync)
            {
                foreach (var album in e.Albums)
                {
                    _albums[album.CollectionId] = album;
                }
            }
        });
        messageBus.Subscribe<AlbumAddedEvent>(e => Cache(e.Album));
        messageBus.Subscribe<AlbumUpdatedEvent>(e => Cache(e.Album));
        messageBus.Subscribe<AlbumRemovedEvent>(e => Remove((Guid)e.Id));
    }

    public TrackCollection? GetItem(Guid id)
    {
        lock (_sync)
        {
            return _albums.GetValueOrDefault(id);
        }
    }

    public async Task<TrackCollection?> GetHydratedItemAsync(Guid id)
    {
        AlbumId albumId;
        int generation;
        lock (_sync)
        {
            if (_hydrated.TryGetValue(id, out var cached))
            {
                cached.LastAccess = ++_accessSeq;
                return cached.Album;
            }

            // Not owned by this store if we have never seen its summary.
            if (!_albums.TryGetValue(id, out var summary))
            {
                return null;
            }

            albumId = summary.Id;
            generation = _generations.GetValueOrDefault(id);
        }

        // Hydrate outside the lock — the DB read must not block other store access.
        Models.Album? full;
        using (var scope = _scopeFactory.CreateScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IAlbumReader>();
            full = await repository.GetAlbumByIdReadOnlyAsync(albumId);
        }

        if (full is null)
        {
            return null;
        }

        full.MediaPool = _mediaPoolService.GetById(full.MediaPoolId);

        lock (_sync)
        {
            // Another caller may have hydrated the same album concurrently; reuse theirs.
            if (_hydrated.TryGetValue(id, out var raceWinner))
            {
                raceWinner.LastAccess = ++_accessSeq;
                return raceWinner.Album;
            }

            // An update that landed while the album was being read makes this copy stale: hand it to the caller
            // that asked, but leave the cache empty so the next caller reads the album afresh.
            if (_generations.GetValueOrDefault(id) == generation)
            {
                Insert(id, full);
            }

            return full;
        }
    }

    // Drops any hydrated copy of one album, so the next hydration re-reads it. Cache() does this for every
    // consumer when the album's own change event arrives — but each subscriber has its own bus queue, so a
    // consumer that reacts to that same event cannot assume this store has processed it first. One that needs
    // a copy no older than the event it is handling calls this itself and then hydrates; a double eviction is
    // free, and the pair happens under this store's lock either way.
    internal void Invalidate(Guid collectionId)
    {
        lock (_sync)
        {
            Discard(collectionId);
        }
    }

    private void Cache(Models.AlbumSnapshot album)
    {
        lock (_sync)
        {
            _albums[album.CollectionId] = album;
            // Drop any stale hydrated copy so the next hydration reflects the update.
            Discard(album.CollectionId);
        }
    }

    private void Remove(Guid id)
    {
        lock (_sync)
        {
            _albums.Remove(id);
            Discard(id);
        }
    }

    // Caller holds _sync.
    private void Insert(Guid id, Models.Album album)
    {
        _hydrated[id] = new HydratedAlbum(album, ++_accessSeq);

        while (_hydrated.Count > MaxHydratedAlbums)
        {
            var oldest = Guid.Empty;
            var oldestAccess = long.MaxValue;
            foreach (var (key, value) in _hydrated)
            {
                if (value.LastAccess < oldestAccess)
                {
                    oldestAccess = value.LastAccess;
                    oldest = key;
                }
            }

            EvictHydrated(oldest);
        }
    }

    // Caller holds _sync. Drops the hydrated copy and marks any hydration still in flight as stale.
    private void Discard(Guid id)
    {
        _generations[id] = _generations.GetValueOrDefault(id) + 1;
        EvictHydrated(id);
    }

    // Caller holds _sync.
    private void EvictHydrated(Guid id)
    {
        _hydrated.Remove(id);
    }

    private sealed class HydratedAlbum(Models.Album album, long lastAccess)
    {
        public Models.Album Album { get; } = album;
        public long LastAccess { get; set; } = lastAccess;
    }
}