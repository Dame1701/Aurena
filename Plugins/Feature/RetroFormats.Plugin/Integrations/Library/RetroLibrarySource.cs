// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Security.Cryptography;
using System.Text;
using Aurena.Core;
using Aurena.Core.MediaLibrary;
using Aurena.Core.Platforms;
using Aurena.Core.TypedIds;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Data.Repository;
using RetroFormats.Plugin.Library;

namespace RetroFormats.Plugin.Integrations.Library;

// The retro plugin's ILibrarySource: maps the retro library into the seam's neutral Library* DTOs so the
// embedded Subsonic server can browse and play retro tunes alongside albums. A RetroCollection is the
// "album", its RetroTracks the "songs", and the machine each tune targets (Platform) is surfaced as the
// genre. Retro has no artist entity, so artists are synthesised from a collection's CustomArtist (a
// deterministic id lets getArtist round-trip); it has no on-disk artwork, so cover art is always absent
// (clients fall back to the type icon). List endpoints page in the database (ORDER BY + LIMIT/OFFSET) —
// retro can be HVSC-sized — each ordering ending in the unique Id tiebreaker so pages don't overlap.
internal sealed class RetroLibrarySource(IServiceScopeFactory scopeFactory, IMediaPoolService mediaPoolService)
    : ILibrarySource
{
    public SourceId SourceId => RetroTrack.Source;

    public string DisplayName => "Retro";

    public async Task<IReadOnlyList<LibraryAlbum>> GetAlbumListAsync(
        AlbumSortMode sort, bool descending, int size, int offset, int? fromYear = null, int? toYear = null)
    {
        if (size <= 0)
        {
            return [];
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<RetroContext>();

        // fromYear/toYear are ignored: CustomYear is free-text ("19xx"), so a DB year-range filter isn't
        // meaningful; the Year sort still orders lexically (fine for 4-digit years).
        return await ToAlbumsAsync(AlbumSummaries(
            OrderForPaging(context.Collections, sort, descending).Skip(offset).Take(size)));
    }

    public async Task<IReadOnlyList<LibraryAlbum>> GetAlbumsByGenreAsync(string genre, int size, int offset)
    {
        if (size <= 0 || !TryResolvePlatform(genre, out var platform))
        {
            return [];
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<RetroContext>();

        return await ToAlbumsAsync(AlbumSummaries(context.Collections
            .Where(c => c.Tracks.Any(t => t.Platform == platform))
            .OrderBy(c => c.CustomName ?? c.Name).ThenBy(c => c.Id)
            .Skip(offset).Take(size)));
    }

    public async Task<IReadOnlyList<LibraryAlbum>> GetRandomAlbumsAsync(int size)
    {
        if (size <= 0)
        {
            return [];
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<RetroContext>();

        // Pick ids cheaply, shuffle, hydrate only the chosen page (random + offset is meaningless).
        var ids = await context.Collections.AsNoTracking().Select(c => c.Id).ToListAsync();
        var picked = ids.OrderBy(_ => Guid.NewGuid()).Take(size).ToList();
        if (picked.Count == 0)
        {
            return [];
        }

        return await ToAlbumsAsync(AlbumSummaries(context.Collections.Where(c => picked.Contains(c.Id))));
    }

    public async Task<(LibraryAlbum Album, IReadOnlyList<LibrarySong> Songs)?> GetAlbumAsync(string albumId)
    {
        if (!RetroCollectionId.TryParse(albumId, out var id))
        {
            return null;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<RetroContext>();
        var collection = await CollectionsWithTracks(context).FirstOrDefaultAsync(c => c.Id == id);
        if (collection is null)
        {
            return null;
        }

        var songs = RetroTrackOrdering.Ordered(collection.Tracks).Select(t => MapSong(t, collection)).ToList();
        return (MapAlbum(collection), songs);
    }

    public async Task<IReadOnlyList<LibrarySong>> SearchSongsAsync(string query, int count, int offset)
    {
        if (count <= 0)
        {
            return [];
        }

        var lower = NormaliseQuery(query);
        var matchAll = lower.Length == 0;
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<RetroContext>();

        // DisplayFileName isn't mapped, so match the stored Name and the (pool-relative) FilePath.
        var tracks = await context.Tracks.AsNoTracking()
            .Where(t => matchAll || t.Name.ToLower().Contains(lower) || t.FilePath.ToLower().Contains(lower))
            .OrderBy(t => t.CollectionId).ThenBy(t => t.Index).ThenBy(t => t.Id)
            .Skip(offset).Take(count)
            .ToListAsync();

        return await MapTracksWithCollectionsAsync(context, tracks);
    }

    public async Task<IReadOnlyList<LibraryAlbum>> SearchAlbumsAsync(string query, int count, int offset)
    {
        if (count <= 0)
        {
            return [];
        }

        var lower = NormaliseQuery(query);
        var matchAll = lower.Length == 0;
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<RetroContext>();

        return await ToAlbumsAsync(AlbumSummaries(context.Collections
            .Where(c => matchAll
                        || c.Name.ToLower().Contains(lower)
                        || c.CustomName != null && c.CustomName.ToLower().Contains(lower)
                        || c.CustomArtist != null && c.CustomArtist.ToLower().Contains(lower))
            .OrderBy(c => c.CustomName ?? c.Name).ThenBy(c => c.Id)
            .Skip(offset).Take(count)));
    }

    public async Task<IReadOnlyList<LibraryArtist>> SearchArtistsAsync(string query, int count, int offset)
    {
        if (count <= 0)
        {
            return [];
        }

        var lower = NormaliseQuery(query);
        var artists = await BuildArtistsAsync();
        return artists
            .Where(a => lower.Length == 0 || a.Name.ToLower().Contains(lower))
            .Skip(offset).Take(count)
            .ToList();
    }

    public async Task<LibrarySong?> GetSongAsync(string songId)
    {
        if (!TrackId.TryParse(songId, out var id))
        {
            return null;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<RetroContext>();
        var track = await context.Tracks.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id);
        if (track?.CollectionId is not { } collectionId)
        {
            return null;
        }

        var collection = await context.Collections.AsNoTracking().FirstOrDefaultAsync(c => c.Id == collectionId);
        return collection is null ? null : MapSong(track, collection);
    }

    public async Task<IReadOnlyList<LibraryArtist>> GetArtistsAsync() => await BuildArtistsAsync();

    public async Task<(LibraryArtist Artist, IReadOnlyList<LibraryAlbum> Albums)?> GetArtistAsync(
        string artistId)
    {
        if (!ArtistId.TryParse(artistId, out var wanted))
        {
            return null;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<RetroContext>();

        // Artist ids are synthesised from the artist name, so they can't be filtered in SQL: project the
        // name parts of every collection, keep those hashing to the wanted id, then hydrate only those. A
        // named composer owns a handful of collections; an un-attributed collection is its own artist.
        var owned = await context.Collections.AsNoTracking()
            .Select(c => new
            {
                c.Id,
                c.CustomArtist,
                c.CustomName,
                c.Name
            })
            .ToListAsync();
        var ids = owned
            .Where(c => ArtistIdFor(c.CustomArtist, c.CustomName, c.Name) == wanted)
            .Select(c => c.Id).ToHashSet();
        if (ids.Count == 0)
        {
            return null;
        }

        var summaries = await AlbumSummaries(context.Collections
                .Where(c => ids.Contains(c.Id))
                .OrderBy(c => c.CustomName ?? c.Name).ThenBy(c => c.Id))
            .ToListAsync();
        var albums = summaries.Select(MapAlbumSummary).ToList();
        var name = ArtistNameOf(summaries[0].CustomArtist, summaries[0].CustomName, summaries[0].Name);
        return (new LibraryArtist(wanted.ToString(), name, albums.Count), albums);
    }

    public async Task<IReadOnlyList<LibraryGenre>> GetGenresAsync()
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<RetroContext>();

        var songCounts = await context.Tracks.AsNoTracking()
            .GroupBy(t => t.Platform)
            .Select(g => new
            {
                Platform = g.Key,
                Count = g.Count()
            })
            .ToListAsync();

        // Distinct (platform, collection) pairs → how many collections carry a tune for each machine.
        var albumCounts = await context.Tracks.AsNoTracking()
            .Where(t => t.CollectionId != null)
            .Select(t => new
            {
                t.Platform,
                t.CollectionId
            })
            .Distinct()
            .GroupBy(x => x.Platform)
            .Select(g => new
            {
                Platform = g.Key,
                Count = g.Count()
            })
            .ToListAsync();
        var albumByPlatform = albumCounts.ToDictionary(x => x.Platform, x => x.Count);

        return songCounts
            .Select(s => new LibraryGenre(
                ComputerPlatformAliases.DisplayName(s.Platform),
                s.Count,
                albumByPlatform.GetValueOrDefault(s.Platform)))
            .OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<IReadOnlyList<LibrarySong>> GetSongsByGenreAsync(string genre, int count, int offset)
    {
        if (count <= 0 || !TryResolvePlatform(genre, out var platform))
        {
            return [];
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<RetroContext>();

        var tracks = await context.Tracks.AsNoTracking()
            .Where(t => t.Platform == platform)
            .OrderBy(t => t.CollectionId).ThenBy(t => t.Index).ThenBy(t => t.Id)
            .Skip(offset).Take(count)
            .ToListAsync();

        return await MapTracksWithCollectionsAsync(context, tracks);
    }

    // Retro holds no on-disk artwork, so rather than 404 (a broken image in the client) serve the same
    // Cpu glyph the desktop grid shows. Retro cover-art ids are always the rc- collection id — songs
    // advertise their collection as their cover art — and rc- is retro-exclusive, so a parseable id is
    // enough to claim it (the shared icon is generic; no per-collection lookup needed).
    public Task<string?> GetCoverArtPathAsync(string id)
        => Task.FromResult(RetroCollectionId.TryParse(id, out _) ? RetroCoverArt.TryGetIconPath() : null);

    // ── Helpers ──────────────────────────────────────────────────────────────────

    private static IQueryable<RetroCollection> CollectionsWithTracks(RetroContext context)
        => context.Collections.Include(c => c.Tracks).AsNoTracking();

    private static IQueryable<AlbumSummary> AlbumSummaries(IQueryable<RetroCollection> collections)
        => collections.Select(c => new AlbumSummary(
            c.Id, c.CustomName, c.Name, c.CustomArtist, c.CustomYear,
            c.Tracks.Select(t => new TrackFacet(t.Duration, t.DateAdded, t.Platform)).ToList()));

    private static async Task<IReadOnlyList<LibraryAlbum>> ToAlbumsAsync(IQueryable<AlbumSummary> summaries)
        => (await summaries.ToListAsync()).Select(MapAlbumSummary).ToList();

    private static IQueryable<RetroCollection> OrderForPaging(
        IQueryable<RetroCollection> query, AlbumSortMode sort, bool descending)
    {
        return sort switch
        {
            AlbumSortMode.Artist => descending
                ? query.OrderByDescending(c => c.CustomArtist).ThenByDescending(c => c.CustomName ?? c.Name)
                    .ThenBy(c => c.Id)
                : query.OrderBy(c => c.CustomArtist).ThenBy(c => c.CustomName ?? c.Name).ThenBy(c => c.Id),
            AlbumSortMode.Year => descending
                ? query.OrderByDescending(c => c.CustomYear).ThenBy(c => c.Id)
                : query.OrderBy(c => c.CustomYear).ThenBy(c => c.Id),
            // Collections carry no date of their own; approximate "newest" by their latest track.
            AlbumSortMode.DateAdded => descending
                ? query.OrderByDescending(c => c.Tracks.Max(t => (DateTime?)t.DateAdded)).ThenBy(c => c.Id)
                : query.OrderBy(c => c.Tracks.Max(t => (DateTime?)t.DateAdded)).ThenBy(c => c.Id),
            _ => descending
                ? query.OrderByDescending(c => c.CustomName ?? c.Name).ThenBy(c => c.Id)
                : query.OrderBy(c => c.CustomName ?? c.Name).ThenBy(c => c.Id)
        };
    }

    // One LibraryArtist per distinct artist name (CustomArtist, or the collection's own name when it has
    // none), each with the number of collections it owns. A light projection over all collections — cheap
    // enough for the (unpaged) artist index.
    private async Task<List<LibraryArtist>> BuildArtistsAsync()
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<RetroContext>();

        var rows = await context.Collections.AsNoTracking()
            .Select(c => new
            {
                c.CustomArtist,
                c.CustomName,
                c.Name
            })
            .ToListAsync();
        return rows
            .GroupBy(c => ArtistNameOf(c.CustomArtist, c.CustomName, c.Name), StringComparer.OrdinalIgnoreCase)
            .Select(g => new LibraryArtist(
                ArtistIdFor(g.First().CustomArtist, g.First().CustomName, g.First().Name).ToString(),
                g.Key, g.Count()))
            .OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private async Task<List<LibrarySong>> MapTracksWithCollectionsAsync(
        RetroContext context, List<RetroTrack> tracks)
    {
        if (tracks.Count == 0)
        {
            return [];
        }

        var collectionIds = tracks.Where(t => t.CollectionId != null)
            .Select(t => t.CollectionId!.Value).Distinct().ToList();
        var collections = await context.Collections.AsNoTracking()
            .Where(c => collectionIds.Contains(c.Id))
            .ToListAsync();
        var byId = collections.ToDictionary(c => c.Id);

        return tracks
            .Where(t => t.CollectionId != null && byId.ContainsKey(t.CollectionId.Value))
            .Select(t => MapSong(t, byId[t.CollectionId!.Value]))
            .ToList();
    }

    private static LibraryAlbum MapAlbum(RetroCollection c)
        => BuildAlbum(c.Id, c.CustomName, c.Name, c.CustomArtist, c.CustomYear,
            c.Tracks.Count, c.Tracks.Sum(t => t.Duration.TotalSeconds),
            c.Tracks.Count == 0 ? null : c.Tracks.Min(t => t.DateAdded),
            c.Tracks.Select(t => t.Platform));

    private static LibraryAlbum MapAlbumSummary(AlbumSummary c)
        => BuildAlbum(c.Id, c.CustomName, c.Name, c.CustomArtist, c.CustomYear,
            c.Tracks.Count, c.Tracks.Sum(t => t.Duration.TotalSeconds),
            c.Tracks.Count == 0 ? null : c.Tracks.Min(t => t.DateAdded),
            c.Tracks.Select(t => t.Platform));

    // One place that assembles a LibraryAlbum from the album's own fields and its tracks' aggregates, shared
    // by the full-entity path (getAlbum) and the light summary path (the browse/list endpoints). The genres
    // are the distinct machines the album's tunes target.
    private static LibraryAlbum BuildAlbum(
        RetroCollectionId id, string? customName, string name, string? customArtist, string? customYear,
        int trackCount, double totalSeconds, DateTime? earliestAdded, IEnumerable<ComputerPlatform> platforms)
        => new(
            id.ToString(),
            RetroCollectionNaming.DisplayName(customName, name),
            ArtistNameOf(customArtist, customName, name),
            ArtistIdFor(customArtist, customName, name).ToString(),
            trackCount,
            (int)totalSeconds,
            ParseYear(customYear),
            earliestAdded ?? default,
            platforms.Distinct().Select(ComputerPlatformAliases.DisplayName).ToList(),
            null);

    private LibrarySong MapSong(RetroTrack track, RetroCollection collection)
    {
        var path = mediaPoolService.ResolvePath(track);
        long size = 0;
        try
        {
            var info = new FileInfo(path);
            if (info.Exists)
            {
                size = info.Length;
            }
        }
        catch
        {
            // Size is advisory; a missing/inaccessible file just reports 0.
        }

        var artist = ArtistNameOf(collection);
        return new LibrarySong(
            track.Id.ToString(),
            TrackTitleOf(track),
            artist,
            ArtistIdFor(collection).ToString(),
            artist,
            AlbumNameOf(collection),
            collection.Id.ToString(),
            path,
            ParseYear(collection.CustomYear),
            (int)track.Duration.TotalSeconds,
            track.Index,
            0,
            track.DateAdded,
            [ComputerPlatformAliases.DisplayName(track.Platform)],
            null,
            size);
    }

    // The desktop display name for a collection: the user's CustomName, else the directory name with
    // HVSC-style underscores shown as spaces (RetroCollectionNaming, shared with the grid and search index).
    private static string AlbumNameOf(RetroCollection collection)
        => RetroCollectionNaming.DisplayName(collection.CustomName, collection.Name);

    // The artist shown for a collection: the user's CustomArtist when set, else the collection's own
    // display name — matching the desktop, which labels a retro collection by its name rather than an
    // invented "Unknown Artist". So an un-attributed collection is its own artist (its tunes grouped under
    // its name) instead of everything collapsing into one bucket.
    private static string ArtistNameOf(RetroCollection collection)
        => ArtistNameOf(collection.CustomArtist, collection.CustomName, collection.Name);

    private static string ArtistNameOf(string? customArtist, string? customName, string autoName)
        => RetroCollectionNaming.ArtistName(customArtist, customName, autoName);

    // Prefer an explicit custom name, then the stored subsong name, then the file-derived label — SID
    // subsongs are themselves unnamed, so the file name is what users actually see and search for.
    private static string TrackTitleOf(RetroTrack track)
    {
        if (!string.IsNullOrWhiteSpace(track.CustomName))
        {
            return track.CustomName!;
        }

        return track.Name is { Length: > 0 } and not "Unknown" ? track.Name : track.DisplayFileName;
    }

    // A stable artist id derived from the artist name so getArtist round-trips without an artist table.
    private static ArtistId ArtistIdFor(RetroCollection collection)
        => ArtistIdFor(collection.CustomArtist, collection.CustomName, collection.Name);

    private static ArtistId ArtistIdFor(string? customArtist, string? customName, string autoName)
    {
        var name = ArtistNameOf(customArtist, customName, autoName).ToLowerInvariant();
        return (ArtistId)new Guid(MD5.HashData(Encoding.UTF8.GetBytes(name)));
    }

    // Leading four digits of the free-text CustomYear ("1988", "19xx" → 1900 becomes 0 here as it has no
    // full four-digit year), else 0.
    private static uint ParseYear(string? customYear)
    {
        if (string.IsNullOrWhiteSpace(customYear))
        {
            return 0;
        }

        var digits = new string(customYear.TakeWhile(char.IsDigit).ToArray());
        return digits.Length == 4 && uint.TryParse(digits, out var year) ? year : 0;
    }

    private static bool TryResolvePlatform(string genre, out ComputerPlatform platform)
    {
        foreach (var candidate in Enum.GetValues<ComputerPlatform>())
        {
            if (ComputerPlatformAliases.DisplayName(candidate).Equals(genre, StringComparison.OrdinalIgnoreCase))
            {
                platform = candidate;
                return true;
            }
        }

        return ComputerPlatformAliases.TryResolve(genre, out platform);
    }

    // Subsonic clients enumerate the whole library by "searching for everything" (query="", "*", or two
    // quote characters); strip the wrapping and let an empty result mean match-all.
    private static string NormaliseQuery(string query)
        => query.Trim().Trim('"', '*').Trim().ToLowerInvariant();

    // A collection projected for the list/browse paths without hydrating its RetroTrack entities: the
    // album's own scalar columns plus only the three per-track facets a summary needs — duration (summed to
    // a runtime), add date (earliest = the album's date) and platform (distinct = the genre chips). An HVSC
    // "collection" can hold thousands of subsongs a browse page never shows, so Include-ing every subsong
    // just to count and total them was the list-path cost. (Duration is stored as SQLite TEXT, so it can't
    // be SUM-ed in SQL — hence the light per-facet pull and the in-memory aggregation; the count, earliest
    // date and distinct platforms all fall out of the same rows.)
    private sealed record AlbumSummary(
        RetroCollectionId Id,
        string? CustomName,
        string Name,
        string? CustomArtist,
        string? CustomYear,
        List<TrackFacet> Tracks);

    private sealed record TrackFacet(TimeSpan Duration, DateTime DateAdded, ComputerPlatform Platform);
}