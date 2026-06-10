// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Data.Repository;
using Album.Plugin.Events;
using Audora.Core;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.Core.TypedIds;
using Microsoft.Extensions.DependencyInjection;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Tracks;

public class AlbumTrackStore : ITrackStore
{
    // Bound on hydrated (track-bearing) albums kept resident. Generous vs. the handful of albums in
    // active use across desktop/web/jukebox, small enough that the track graphs never dominate.
    private const int MaxHydratedAlbums = 64;

    // Resident track-less summaries (header/artwork), kept current by the library events.
    private readonly Dictionary<Guid, Models.Album> _albums = new();

    // On-demand hydrated albums (with tracks), LRU-bounded. Shared hydration cache for every
    // consumer that needs tracks: album open, web/remote, jukebox, Subsonic.
    private readonly Dictionary<Guid, HydratedAlbum> _hydrated = new();

    // trackId -> track, populated as albums are hydrated, so ResolveTrackFilePath works for albums
    // whose summaries carry no tracks.
    private readonly Dictionary<TrackId, Models.AlbumTrack> _trackIndex = new();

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

        messageBus.Subscribe<AlbumsAddedEvent>(e =>
        {
            lock (_sync)
            {
                foreach (var album in e.Albums)
                {
                    _albums[album.CollectionId] = album;
                }
            }
        }).BindToApplicationLifetime();
        messageBus.Subscribe<AlbumAddedEvent>(e => Cache(e.Album)).BindToApplicationLifetime();
        messageBus.Subscribe<AlbumUpdatedEvent>(e => Cache(e.Album)).BindToApplicationLifetime();
        messageBus.Subscribe<AlbumRemovedEvent>(e => Remove((Guid)e.Id)).BindToApplicationLifetime();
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
        }

        // Hydrate outside the lock — the DB read must not block other store access.
        Models.Album? full;
        using (var scope = _scopeFactory.CreateScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();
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

            Insert(id, full);
            return full;
        }
    }

    public string? ResolveTrackFilePath(TrackId trackId)
    {
        lock (_sync)
        {
            if (_trackIndex.TryGetValue(trackId, out var indexed))
            {
                return _mediaPoolService.ResolvePath(indexed);
            }

            // Fall back to any album whose summary happens to carry tracks (e.g. just-scanned).
            foreach (var album in _albums.Values)
            {
                var track = album.Tracks.FirstOrDefault(t => t.Id == trackId);
                if (track is not null)
                {
                    return _mediaPoolService.ResolvePath(track);
                }
            }
        }

        return null;
    }

    private void Cache(Models.Album album)
    {
        lock (_sync)
        {
            _albums[album.CollectionId] = album;
            // Drop any stale hydrated copy so the next hydration reflects the update.
            EvictHydrated(album.CollectionId);
        }
    }

    private void Remove(Guid id)
    {
        lock (_sync)
        {
            _albums.Remove(id);
            EvictHydrated(id);
        }
    }

    // Caller holds _sync.
    private void Insert(Guid id, Models.Album album)
    {
        _hydrated[id] = new HydratedAlbum(album, ++_accessSeq);
        foreach (var track in album.Tracks)
        {
            _trackIndex[track.Id] = track;
        }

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

    // Caller holds _sync.
    private void EvictHydrated(Guid id)
    {
        if (!_hydrated.Remove(id, out var removed))
        {
            return;
        }

        foreach (var track in removed.Album.Tracks)
        {
            _trackIndex.Remove(track.Id);
        }
    }

    private sealed class HydratedAlbum(Models.Album album, long lastAccess)
    {
        public Models.Album Album { get; } = album;
        public long LastAccess { get; set; } = lastAccess;
    }
}
