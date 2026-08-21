// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Linq.Expressions;
using Albums.Plugin.Data.Models;
using Aurena.Core.MediaLibrary;
using Aurena.Core.TypedIds;
using Microsoft.EntityFrameworkCore;

namespace Albums.Plugin.Data.Repository;

internal interface IAlbumRepository
{
    Task AddOrUpdateAsync(Album album);
    Task<Album?> GetAlbumByIdAsync(AlbumId id);
    Task<Guid?> GetAlbumVersionAsync(AlbumId id);
    Task<Album?> GetAlbumByIdReadOnlyAsync(AlbumId id);
    Task<List<AlbumId>> GetAllAlbumIdsAsync();
    Task<List<Album>> GetAlbumsByIdsWithTracksAsync(IReadOnlyCollection<AlbumId> ids);
    Task<List<Album>> GetAlbumsInPoolsWithTracksAsync(IReadOnlyCollection<MediaPoolId> poolIds);
    Task<int> CountTracksInPoolAsync(MediaPoolId poolId);
    Task<List<AlbumId>> GetAlbumIdsInPoolAsync(MediaPoolId poolId);
    Task<List<AlbumTrack>> GetTracksByIdsAsync(IReadOnlyCollection<TrackId> ids);
    Task<List<Album>> GetAllAlbumsAsync();
    IAsyncEnumerable<Album> GetAllAlbumSummariesAsyncEnumerable(AlbumSortMode mode, bool descending);
    IAsyncEnumerable<Album> GetAllAlbumsWithTracksAsyncEnumerable();
    Task BackfillGenreIndexAsync();
    void ExpectVersion(Album album, Guid expectedVersion);
    Task<Album?> FindAlbumByLocationAsync(MediaPoolId poolId, string directoryPath);
    void Detach(Album album);
    Task<IReadOnlyList<TrackId>> RemoveStaleTracksAsync(AlbumId albumId, HashSet<string> currentRelativePaths);
    Task UpdateTrackDetailsAsync(TrackId trackId, string name, int index, int discNumber, string? mbRecordingId);
    Task UpdateTrackDurationAsync(TrackId trackId, TimeSpan duration);
    Task UpdateTrackFilePathsAsync(IReadOnlyDictionary<TrackId, string> newRelativePaths);
    Task<IReadOnlyList<TrackId>> DeleteAlbumAsync(AlbumId id);
    Task<Album?> FindByReleaseGroupIdAsync(string mbReleaseGroupId);
}

internal class AlbumRepository(AlbumContext context) : IAlbumRepository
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

        // Bump the concurrency token only when the album graph actually changed (a new album, a track
        // or metadata edit, a genre change) — never for a no-op re-scan. This keeps the token meaningful
        // (any real change invalidates a version another writer holds; EF's WHERE clause uses the
        // OriginalValue, which a concurrency-checked caller overrides via ExpectVersion), avoids
        // rewriting every row on a full-library re-scan, and lets the scan tell a real change from an
        // unchanged re-seen album — SaveChanges returns 0 — so it only reports genuine updates.
        if (HasPendingContentChanges())
        {
            album.Version = Guid.NewGuid();
        }
    }

    // Makes the next save check against the version the caller loaded (not the value re-read from the
    // database moments ago), so a change committed during the caller's edit session is detected as a
    // DbUpdateConcurrencyException. The album must be tracked by this repository's context.
    public void ExpectVersion(Album album, Guid expectedVersion)
    {
        context.Entry(album).Property(a => a.Version).OriginalValue = expectedVersion;
    }

    public Task<Album?> GetAlbumByIdAsync(AlbumId id)
    {
        return FindAlbumAsync(a => a.Id == id);
    }

    // Cheap scalar read of just the concurrency token, for the editor's pre-save conflict check. Null
    // when the album no longer exists.
    public Task<Guid?> GetAlbumVersionAsync(AlbumId id)
    {
        return _dbSet.Where(a => a.Id == id).Select(a => (Guid?)a.Version).FirstOrDefaultAsync();
    }

    public async Task<Album?> GetAlbumByIdReadOnlyAsync(AlbumId id)
    {
        var album = await AlbumsWithIncludes()
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == id);

        if (album is not null)
        {
            SyncArtistName(album);
        }

        return album;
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
        var albums = await AlbumsWithIncludes()
            .AsNoTracking()
            .Where(a => idList.Contains(a.Id))
            .ToListAsync();

        albums.ForEach(SyncArtistName);
        return albums;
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

    public async Task<List<Album>> GetAllAlbumsAsync()
    {
        var albums = await AlbumsWithIncludes().AsNoTracking().ToListAsync();
        albums.ForEach(SyncArtistName);
        return albums;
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
        var albums = await AlbumsWithIncludes()
            .AsNoTracking()
            .Where(a => poolList.Contains(a.MediaPoolId))
            .ToListAsync();

        albums.ForEach(SyncArtistName);
        return albums;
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
            SyncArtistName(album);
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
            SyncArtistName(album);
            yield return album;
        }
    }

    // Reconciles the genre index with album.Genres (the source of truth). Runs at startup: populates
    // albums saved before the index existed, and drops any orphaned rows. Idempotent — steady-state
    // writes/deletes keep the index in sync, so this is just a safety net that makes the index
    // self-healing on each launch.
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

    public Task<Album?> FindAlbumByLocationAsync(MediaPoolId poolId, string directoryPath)
    {
        return FindAlbumAsync(a => a.MediaPoolId == poolId && a.DirectoryPath == directoryPath);
    }

    public void Detach(Album album)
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

    public Task<Album?> FindByReleaseGroupIdAsync(string mbReleaseGroupId)
    {
        return FindAlbumAsync(a => a.MbReleaseGroupId == mbReleaseGroupId);
    }

    // Whether the tracked graph has any change other than the concurrency token itself: a new or
    // removed row, or a modified property that isn't Version. The scan detaches each album after its
    // commit, so the tracker holds only the current album's graph here.
    private bool HasPendingContentChanges()
    {
        context.ChangeTracker.DetectChanges();
        return context.ChangeTracker.Entries().Any(e =>
            e.State is EntityState.Added or EntityState.Deleted ||
            e.State == EntityState.Modified &&
            e.Properties.Any(p => p.IsModified && p.Metadata.Name != nameof(Album.Version)));
    }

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

    private static IQueryable<Album> OrderAlbums(IQueryable<Album> query, AlbumSortMode mode,
        bool descending)
    {
        return mode switch
        {
            AlbumSortMode.Artist => descending
                ? query.OrderByDescending(a => a.ArtistRef!.SortName).ThenBy(a => a.Year).ThenBy(a => a.SortName)
                : query.OrderBy(a => a.ArtistRef!.SortName).ThenBy(a => a.Year).ThenBy(a => a.SortName),
            AlbumSortMode.Year => descending
                ? query.OrderByDescending(a => a.Year)
                : query.OrderBy(a => a.Year),
            AlbumSortMode.DateAdded => descending
                ? query.OrderByDescending(a => a.DateAdded)
                : query.OrderBy(a => a.DateAdded),
            _ => descending
                ? query.OrderByDescending(a => a.SortName).ThenBy(a => a.Year)
                : query.OrderBy(a => a.SortName).ThenBy(a => a.Year)
        };
    }

    private IQueryable<Album> AlbumsWithIncludes()
    {
        return _dbSet.Include(a => a.Tracks).Include(a => a.ArtistRef);
    }

    private async Task<Album?> FindAlbumAsync(Expression<Func<Album, bool>> predicate)
    {
        var album = await AlbumsWithIncludes().FirstOrDefaultAsync(predicate);
        if (album is not null)
        {
            SyncArtistName(album);
        }

        return album;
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

    private static void SyncArtistName(Album album)
    {
        album.Artist = album.ArtistRef?.Name ?? string.Empty;
    }
}