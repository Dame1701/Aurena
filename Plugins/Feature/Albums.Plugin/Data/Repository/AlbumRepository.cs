// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Linq.Expressions;
using Albums.Plugin.Data.Models;
using Aurena.Core.MediaLibrary;
using Aurena.Core.TypedIds;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Albums.Plugin.Data.Repository;

// Answering questions about the library. Every read here is untracked: the entities that come back are
// snapshots, safe to hand across threads and never written back by a later SaveChanges.
internal interface IAlbumReader
{
    Task<Album?> GetAlbumByIdReadOnlyAsync(AlbumId id);
    Task<Album?> FindAlbumByLocationReadOnlyAsync(MediaPoolId poolId, string directoryPath);
    Task<Guid?> GetAlbumVersionAsync(AlbumId id);
    Task<List<AlbumId>> GetAllAlbumIdsAsync();
    Task<List<Album>> GetAlbumsByIdsWithTracksAsync(IReadOnlyCollection<AlbumId> ids);
    Task<List<Album>> GetAlbumsInPoolsWithTracksAsync(IReadOnlyCollection<MediaPoolId> poolIds);
    Task<int> CountTracksInPoolAsync(MediaPoolId poolId);
    Task<List<AlbumId>> GetAlbumIdsInPoolAsync(MediaPoolId poolId);
    Task<List<AlbumTrack>> GetTracksByIdsAsync(IReadOnlyCollection<TrackId> ids);
    Task<List<Album>> GetAllAlbumsAsync();
    IAsyncEnumerable<Album> GetAllAlbumSummariesAsyncEnumerable(AlbumSortMode mode, bool descending);
    IAsyncEnumerable<Album> GetAllAlbumsWithTracksAsyncEnumerable();
}

// Changing the library: loads an album so it can be edited, then stages the change. Staged only -- the
// caller that owns the scope commits once through the unit of work.
internal interface IAlbumWriter
{
    Task<Album?> GetTrackedAlbumByIdAsync(AlbumId id);
    Task<Album?> FindTrackedAlbumByLocationAsync(MediaPoolId poolId, string directoryPath);
    Task AddOrUpdateAsync(Album album);

    // AddOrUpdateAsync for an edit made against a version the caller loaded earlier: the save is rejected
    // (DbUpdateConcurrencyException) if another writer has moved the album on since.
    Task StageEditAsync(Album album, Guid expectedVersion);

    // Lets go of an album whose commit is done, so a long scan does not pile the whole library into memory.
    void Release(Album album);

    Task BackfillGenreIndexAsync();
    Task<IReadOnlyList<TrackId>> RemoveStaleTracksAsync(AlbumId albumId, HashSet<string> currentRelativePaths);
    Task UpdateTrackDetailsAsync(TrackId trackId, string name, int index, int discNumber, string? mbRecordingId);
    Task UpdateTrackDurationAsync(TrackId trackId, TimeSpan duration);
    Task UpdateTrackFilePathsAsync(IReadOnlyDictionary<TrackId, string> newRelativePaths);
    Task<IReadOnlyList<TrackId>> DeleteAlbumAsync(AlbumId id);
}

internal class AlbumRepository(AlbumContext context) : IAlbumReader, IAlbumWriter
{
    private readonly DbSet<Album> _dbSet = context.Set<Album>();

    public async Task AddOrUpdateAsync(Album album)
    {
        var artist = await FindOrCreateArtistAsync(album.Artist);
        album.ArtistId = artist.Id;
        album.ArtistRef = artist;
        album.SortName = AlbumSortKey.For(album.Name);

        foreach (var track in album.Tracks)
        {
            track.AlbumId = album.Id;
        }

        if (context.Entry(album).State == EntityState.Detached)
        {
            await _dbSet.AddAsync(album);
        }

        await SyncGenreIndexAsync(album);

        StampVersionIfChanged(album);
    }

    // Makes the save check against the version the caller loaded (not the value re-read from the database
    // moments ago), so a change committed during the caller's edit session is detected as a
    // DbUpdateConcurrencyException. The album must be tracked by this repository's context.
    public async Task StageEditAsync(Album album, Guid expectedVersion)
    {
        await AddOrUpdateAsync(album);
        context.Entry(album).Property(a => a.Version).OriginalValue = expectedVersion;
    }

    public Task<Album?> GetTrackedAlbumByIdAsync(AlbumId id)
    {
        return FindAlbumAsync(a => a.Id == id);
    }

    // Cheap scalar read of just the concurrency token, for the editor's pre-save conflict check. Null
    // when the album no longer exists.
    public Task<Guid?> GetAlbumVersionAsync(AlbumId id)
    {
        return _dbSet.Where(a => a.Id == id).Select(a => (Guid?)a.Version).FirstOrDefaultAsync();
    }

    public Task<Album?> GetAlbumByIdReadOnlyAsync(AlbumId id)
    {
        return AlbumsWithIncludes()
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == id);
    }

    public Task<List<AlbumId>> GetAllAlbumIdsAsync()
    {
        return _dbSet.AsNoTracking().Select(a => a.Id).ToListAsync();
    }

    public async Task<List<Album>> GetAlbumsByIdsWithTracksAsync(IReadOnlyCollection<AlbumId> ids)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var idList = ids.ToList();
        return await AlbumsWithIncludes()
            .AsNoTracking()
            .Where(a => idList.Contains(a.Id))
            .ToListAsync();
    }

    public Task<List<AlbumTrack>> GetTracksByIdsAsync(IReadOnlyCollection<TrackId> ids)
    {
        if (ids.Count == 0)
        {
            return Task.FromResult<List<AlbumTrack>>([]);
        }

        return context.Set<AlbumTrack>()
            .AsNoTracking()
            .Where(t => ids.Contains(t.Id))
            .ToListAsync();
    }

    public Task<List<Album>> GetAllAlbumsAsync()
    {
        return AlbumsWithIncludes().AsNoTracking().ToListAsync();
    }

    // The albums (with tracks) living in the given pools — the pool-scoped read the deep-loudness enumeration
    // uses, so analysing one pool never loads every album in the library. Mirrors GetAlbumsByIdsWithTracksAsync,
    // filtering on MediaPoolId instead of album id.
    public async Task<List<Album>> GetAlbumsInPoolsWithTracksAsync(IReadOnlyCollection<MediaPoolId> poolIds)
    {
        if (poolIds.Count == 0)
        {
            return [];
        }

        var poolList = poolIds.ToList();
        return await AlbumsWithIncludes()
            .AsNoTracking()
            .Where(a => poolList.Contains(a.MediaPoolId))
            .ToListAsync();
    }

    // How many tracks live in a pool — the count the media-pool delete confirmation shows before a hard
    // cascade. A COUNT on the server, no rows materialised.
    public Task<int> CountTracksInPoolAsync(MediaPoolId poolId)
        => _dbSet.Where(a => a.MediaPoolId == poolId).SelectMany(a => a.Tracks).CountAsync();

    // The albums in a pool, ids only — the set a pool removal deletes one by one (reusing DeleteAlbumAsync so
    // each album's genre-index rows and track ids are handled the same way a single delete does).
    public async Task<List<AlbumId>> GetAlbumIdsInPoolAsync(MediaPoolId poolId)
        => await _dbSet.Where(a => a.MediaPoolId == poolId).Select(a => a.Id).ToListAsync();

    public async IAsyncEnumerable<Album> GetAllAlbumSummariesAsyncEnumerable(
        AlbumSortMode mode, bool descending)
    {
        await foreach (var album in OrderAlbums(_dbSet.Include(a => a.ArtistRef), mode, descending)
                           .AsNoTracking()
                           .AsAsyncEnumerable())
        {
            yield return album;
        }
    }

    // Streams every album with its tracks (and artist) one at a time instead of materializing the whole
    // library at once, so a full reconcile/backfill stays bounded in memory on large libraries. Mirrors the
    // summary enumerable but carries tracks, because the facet projection is per-track. Ordered by id so EF
    // builds each album's track graph from a contiguous run of rows as it streams (single query, not split).
    public async IAsyncEnumerable<Album> GetAllAlbumsWithTracksAsyncEnumerable()
    {
        await foreach (var album in AlbumsWithIncludes()
                           .AsNoTracking()
                           .OrderBy(a => a.Id)
                           .AsAsyncEnumerable())
        {
            yield return album;
        }
    }

    // Startup catch-up for the genre index (album.Genres is the source of truth): indexes albums that have
    // no index rows at all (saved before the index existed) and drops rows whose album is gone. It does NOT
    // refresh an album that already has some index rows -- steady-state writes (SyncGenreIndexAsync) keep
    // those in step. Idempotent.
    public async Task BackfillGenreIndexAsync()
    {
        var genreSet = context.Set<AlbumGenre>();

        // Drop index rows whose album no longer exists (anti-join → NOT EXISTS in SQL).
        var orphans = await genreSet.Where(g => !_dbSet.Any(a => a.Id == g.AlbumId)).ToListAsync();
        if (orphans.Count > 0)
        {
            genreSet.RemoveRange(orphans);
        }

        var indexed = (await genreSet.Select(g => g.AlbumId).Distinct().ToListAsync()).ToHashSet();

        var albums = await _dbSet.AsNoTracking()
            .Select(a => new
            {
                a.Id,
                a.Genres
            })
            .ToListAsync();

        foreach (var album in albums)
        {
            if (album.Genres.Count == 0 || indexed.Contains(album.Id))
            {
                continue;
            }

            foreach (var name in album.Genres.Where(g => !string.IsNullOrWhiteSpace(g))
                         .Distinct(StringComparer.OrdinalIgnoreCase))
            {
                genreSet.Add(new AlbumGenre
                {
                    AlbumId = album.Id,
                    Name = name
                });
            }
        }
    }

    public Task<Album?> FindTrackedAlbumByLocationAsync(MediaPoolId poolId, string directoryPath)
    {
        return FindAlbumAsync(a => a.MediaPoolId == poolId && a.DirectoryPath == directoryPath);
    }

    public Task<Album?> FindAlbumByLocationReadOnlyAsync(MediaPoolId poolId, string directoryPath)
    {
        return AlbumsWithIncludes()
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.MediaPoolId == poolId && a.DirectoryPath == directoryPath);
    }

    public void Release(Album album)
    {
        foreach (var track in album.Tracks)
        {
            context.Entry(track).State = EntityState.Detached;
        }

        context.Entry(album).State = EntityState.Detached;
    }

    public async Task<IReadOnlyList<TrackId>> RemoveStaleTracksAsync(AlbumId albumId,
        HashSet<string> currentRelativePaths)
    {
        var album = await _dbSet.Include(a => a.Tracks).FirstOrDefaultAsync(a => a.Id == albumId);
        if (album is null)
        {
            return [];
        }

        var stale = album.Tracks.Where(t => !currentRelativePaths.Contains(t.FilePath)).ToList();
        foreach (var track in stale)
        {
            context.Remove(track);
        }

        return stale.ConvertAll(t => t.Id);
    }

    public Task UpdateTrackDetailsAsync(TrackId trackId, string name, int index, int discNumber,
        string? mbRecordingId)
    {
        return UpdateTrackAsync(trackId, track =>
        {
            track.Name = name;
            track.Index = index;
            track.DiscNumber = discNumber;

            // Only stamp a recording id when we actually have one, so a plain metadata save never wipes
            // an id already on the row (e.g. from a scan import that wrote no sidecar).
            if (!string.IsNullOrEmpty(mbRecordingId))
            {
                track.MbRecordingId = mbRecordingId;
            }
        });
    }

    public Task UpdateTrackDurationAsync(TrackId trackId, TimeSpan duration)
    {
        return UpdateTrackAsync(trackId, track => track.Duration = duration);
    }

    public async Task UpdateTrackFilePathsAsync(IReadOnlyDictionary<TrackId, string> newRelativePaths)
    {
        var trackSet = context.Set<AlbumTrack>();
        var ids = newRelativePaths.Keys.ToList();
        var tracks = await trackSet.Where(t => ids.Contains(t.Id)).ToListAsync();

        foreach (var track in tracks)
        {
            if (newRelativePaths.TryGetValue(track.Id, out var newPath))
            {
                track.FilePath = newPath;
            }
        }
    }

    public async Task<IReadOnlyList<TrackId>> DeleteAlbumAsync(AlbumId id)
    {
        var album = await _dbSet.Include(a => a.Tracks).FirstOrDefaultAsync(a => a.Id == id);
        if (album is null)
        {
            return [];
        }

        // The genre index has no navigation from Album and isn't covered by EF's client cascade (and
        // SQLite foreign-key enforcement is off), so remove its rows explicitly — the same way the index
        // is maintained on write. Tracks, by contrast, are Included above so EF cascades them.
        var genreRows = await context.Set<AlbumGenre>().Where(g => g.AlbumId == id).ToListAsync();
        context.Set<AlbumGenre>().RemoveRange(genreRows);

        var removedTrackIds = album.Tracks.ConvertAll(t => t.Id);
        _dbSet.Remove(album);
        return removedTrackIds;
    }

    // Bumps the concurrency token only when this album's own rows changed (a new album, a track or metadata
    // edit, a genre change) -- never for a no-op re-scan. That keeps the token meaningful (any real change
    // invalidates a version another writer holds; EF's WHERE clause uses the OriginalValue, which a
    // concurrency-checked caller overrides via ExpectVersion), avoids rewriting every row on a full-library
    // re-scan, and lets the scan tell a real change from an unchanged re-seen album -- SaveChanges returns 0
    // -- so it only reports genuine updates. Other albums staged on the same context do not count.
    private void StampVersionIfChanged(Album album)
    {
        context.ChangeTracker.DetectChanges();
        if (context.ChangeTracker.Entries().Any(e => BelongsTo(e, album.Id) && HasContentChange(e)))
        {
            album.Version = Guid.NewGuid();
        }
    }

    // The album's own rows: itself, its tracks and its genre-index rows. Tracks and genres are matched on
    // the foreign key, not the Tracks collection, so a track staged for removal still counts.
    private static bool BelongsTo(EntityEntry entry, AlbumId albumId) => entry.Entity switch
    {
        Album a => a.Id == albumId,
        AlbumTrack t => t.AlbumId == albumId,
        AlbumGenre g => g.AlbumId == albumId,
        _ => false
    };

    // A new or removed row, or a modified property that isn't the concurrency token itself.
    private static bool HasContentChange(EntityEntry entry) =>
        entry.State is EntityState.Added or EntityState.Deleted ||
        entry.State == EntityState.Modified &&
        entry.Properties.Any(p => p.IsModified && p.Metadata.Name != nameof(Album.Version));

    // Rebuilds the album's rows in the AlbumGenre index from album.Genres (the source of truth). Works
    // for both a brand-new album (no existing rows) and an edited one (genres may have changed): delete
    // what's there, stage the current set. Staged only — the caller commits via the unit of work.
    private async Task SyncGenreIndexAsync(Album album)
    {
        var genreSet = context.Set<AlbumGenre>();
        var existing = await genreSet.Where(g => g.AlbumId == album.Id).ToListAsync();

        var desired = album.Genres
            .Where(g => !string.IsNullOrWhiteSpace(g))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        // Diff rather than delete-all-and-re-add: stage only genres that are genuinely gone or new, so
        // an unchanged genre set stages nothing. A blanket rewrite would churn the change tracker (and
        // the DB) on every re-scan and make every album look modified.
        var toRemove = existing
            .Where(e => !desired.Contains(e.Name, StringComparer.OrdinalIgnoreCase))
            .ToList();
        if (toRemove.Count > 0)
        {
            genreSet.RemoveRange(toRemove);
        }

        var existingNames = existing.Select(e => e.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var name in desired.Where(n => !existingNames.Contains(n)))
        {
            genreSet.Add(new AlbumGenre
            {
                AlbumId = album.Id,
                Name = name
            });
        }
    }

    private async Task<Artist> FindOrCreateArtistAsync(string name)
    {
        var artistSet = context.Set<Artist>();

        var tracked = artistSet.Local.FirstOrDefault(a => a.Name == name);
        if (tracked is not null)
        {
            return tracked;
        }

        var artist = await artistSet.FirstOrDefaultAsync(a => a.Name == name);
        if (artist is not null)
        {
            return artist;
        }

        artist = new Artist(name)
        {
            SortName = AlbumSortKey.For(name)
        };
        await artistSet.AddAsync(artist);
        return artist;
    }

    // The order itself is AlbumSortRules'; this only says how to read each field from an Album row.
    private static IQueryable<Album> OrderAlbums(IQueryable<Album> query, AlbumSortMode mode,
        bool descending)
    {
        IOrderedQueryable<Album>? ordered = null;
        foreach (var step in AlbumSortRules.For(mode))
        {
            var key = KeyOf(step.Field);
            var reversed = step.FollowsDirection && descending;
            ordered = (ordered, reversed) switch
            {
                (null, true) => query.OrderByDescending(key),
                (null, false) => query.OrderBy(key),
                (not null, true) => ordered.ThenByDescending(key),
                (not null, false) => ordered.ThenBy(key)
            };
        }

        return ordered ?? query;
    }

    private static Expression<Func<Album, object>> KeyOf(AlbumSortField field) => field switch
    {
        AlbumSortField.ArtistSortName => a => a.ArtistRef!.SortName,
        AlbumSortField.SortName => a => a.SortName,
        AlbumSortField.Year => a => a.Year,
        _ => a => a.DateAdded
    };

    private IQueryable<Album> AlbumsWithIncludes()
    {
        return _dbSet.Include(a => a.Tracks).Include(a => a.ArtistRef);
    }

    private Task<Album?> FindAlbumAsync(Expression<Func<Album, bool>> predicate)
    {
        return AlbumsWithIncludes().FirstOrDefaultAsync(predicate);
    }

    private async Task UpdateTrackAsync(TrackId trackId, Action<AlbumTrack> mutate)
    {
        var track = await context.Set<AlbumTrack>().FirstOrDefaultAsync(t => t.Id == trackId);
        if (track is null)
        {
            return;
        }

        mutate(track);
    }
}