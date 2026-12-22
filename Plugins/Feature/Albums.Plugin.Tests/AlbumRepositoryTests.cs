// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.MediaLibrary;
using Aurena.Core.TypedIds;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using AlbumContext = Albums.Plugin.Data.Repository.AlbumContext;
using AlbumRepository = Albums.Plugin.Data.Repository.AlbumRepository;
using AlbumEntity = Albums.Plugin.Data.Models.Album;
using ArtistEntity = Albums.Plugin.Data.Models.Artist;
using GenreEntity = Albums.Plugin.Data.Models.AlbumGenre;
using TrackEntity = Albums.Plugin.Data.Models.AlbumTrack;

namespace Albums.Plugin.Tests;

// Exercises AlbumRepository against a real (in-memory) SQLite database. The heart of these tests is
// OrderAlbums, the grid sort that runs in the DB query — the area with a documented history of
// regressions (article stripping, collation, sort-mode handling). SortName is derived by
// AlbumSortKey.For (strip leading article, lowercase, alphanumeric only), so the DB's BINARY
// collation orders the lowercased keys predictably.
public sealed class AlbumRepositoryTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<AlbumContext> _options;

    public AlbumRepositoryTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();
        _options = new DbContextOptionsBuilder<AlbumContext>()
            .UseSqlite(_connection)
            .Options;

        using var context = new AlbumContext(_options);
        context.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _connection.Dispose();
    }

    // ── Album-name sort (default mode) ───────────────────────────────────────────

    [Fact]
    public async Task Sort_ByAlbum_Ascending_StripsLeadingArticles()
    {
        // Arrange — "The Abbey" sorts under "abbey", so it leads (the article is stripped, not sorted on).
        await SeedAsync(Album("Zoo"), Album("The Abbey"), Album("Berlin"));

        // Act / Assert
        Assert.Equal(["The Abbey", "Berlin", "Zoo"], await SortedNamesAsync(AlbumSortMode.Album, false));
    }

    [Fact]
    public async Task Sort_ByAlbum_Descending_ReversesOrder()
    {
        // Arrange
        await SeedAsync(Album("Zoo"), Album("The Abbey"), Album("Berlin"));

        // Act / Assert
        Assert.Equal(["Zoo", "Berlin", "The Abbey"], await SortedNamesAsync(AlbumSortMode.Album, true));
    }

    // ── Artist sort ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task Sort_ByArtist_Ascending_UsesArtistSortNameWithArticleStripped()
    {
        // Arrange
        await SeedAsync(
            Album("Album Q", "Queen"),
            Album("Album A", "ABBA"),
            Album("Album B", "The Beatles")); // sorts under "beatles"

        // Act / Assert — abba < beatles < queen.
        Assert.Equal(["Album A", "Album B", "Album Q"],
            await SortedNamesAsync(AlbumSortMode.Artist, false));
    }

    [Fact]
    public async Task Sort_ByArtist_TieBrokenByYearThenAlbum()
    {
        // Arrange
        await SeedAsync(
            Album("Later", "Queen", 1980),
            Album("Earlier", "Queen", 1975));

        // Act / Assert — same artist, so ordered by ascending year.
        Assert.Equal(["Earlier", "Later"], await SortedNamesAsync(AlbumSortMode.Artist, false));
    }

    // ── Year sort ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Sort_ByYear_OrdersNumerically()
    {
        // Arrange
        await SeedAsync(
            Album("Mid", year: 2005),
            Album("Old", year: 1999),
            Album("New", year: 2012));

        // Act / Assert
        Assert.Equal(["Old", "Mid", "New"], await SortedNamesAsync(AlbumSortMode.Year, false));
        Assert.Equal(["New", "Mid", "Old"], await SortedNamesAsync(AlbumSortMode.Year, true));
    }

    // ── Date-added sort ──────────────────────────────────────────────────────────

    [Fact]
    public async Task Sort_ByDateAdded_OrdersChronologically()
    {
        // Arrange
        await SeedAsync(
            Album("Second", dateAdded: new DateTime(2024, 6, 1, 0, 0, 0, DateTimeKind.Utc)),
            Album("First", dateAdded: new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc)),
            Album("Third", dateAdded: new DateTime(2024, 12, 1, 0, 0, 0, DateTimeKind.Utc)));

        // Act / Assert
        Assert.Equal(["First", "Second", "Third"], await SortedNamesAsync(AlbumSortMode.DateAdded, false));
    }

    // ── Insert / retrieve ────────────────────────────────────────────────────────

    [Fact]
    public async Task AddOrUpdate_InsertsNewAlbumWithTracks()
    {
        // Arrange
        var album = Album("Debut", "Newcomer");
        album.Tracks.Add(new TrackEntity("Newcomer/Debut/01.flac")
        {
            Name = "Opener",
            Index = 1
        });

        // Act
        await using (var context = NewContext())
        {
            await new AlbumRepository(context).AddOrUpdateAsync(album);
            await context.SaveChangesAsync();
        }

        // Assert
        await using var read = NewContext();
        var loaded = await new AlbumRepository(read).GetAlbumByIdReadOnlyAsync(album.Id);
        Assert.NotNull(loaded);
        Assert.Equal("Newcomer", loaded!.Artist); // read through to the FK name
        Assert.Single(loaded.Tracks);
    }

    [Fact]
    public async Task AddOrUpdate_SetsSortNameFromAlbumName()
    {
        // Arrange
        var album = Album("The Wall");
        await SeedAsync(album);

        // Act
        await using var context = NewContext();
        var loaded = await new AlbumRepository(context).GetTrackedAlbumByIdAsync(album.Id);

        // Assert
        Assert.Equal("wall", loaded!.SortName);
    }

    // ── Update of a tracked album ────────────────────────────────────────────────

    [Fact]
    public async Task AddOrUpdate_TrackedAlbum_PersistsFieldEditsAndAddedTracks()
    {
        // Arrange — seed, then reload the album *tracked* and mutate it in place, exactly as every
        // production caller does (scan, tag-write, detail edit). AddOrUpdate re-derives the artist FK
        // and sort key; the field edits and the newly-added track ride on the change tracker.
        var album = Album("Mix", "Old Artist");
        album.Tracks.Add(new TrackEntity("Mix/keep.flac")
        {
            Name = "Keep",
            Index = 1
        });
        await SeedAsync(album);

        // Act
        await using (var context = NewContext())
        {
            var repo = new AlbumRepository(context);
            var tracked = await repo.GetTrackedAlbumByIdAsync(album.Id);
            tracked!.Name = "Remix";
            tracked.Artist = "New Artist";
            tracked.Tracks.Add(new TrackEntity("Mix/new.flac")
            {
                Name = "New",
                Index = 2
            });

            await repo.AddOrUpdateAsync(tracked);
            await context.SaveChangesAsync();
        }

        // Assert
        await using var verify = NewContext();
        var loaded = await new AlbumRepository(verify).GetAlbumByIdReadOnlyAsync(album.Id);
        Assert.Equal("Remix", loaded!.Name);
        Assert.Equal("remix", loaded.SortName); // re-derived from the new name
        Assert.Equal("New Artist", loaded.Artist); // artist FK re-resolved
        Assert.Equal(["Keep", "New"], loaded.Tracks.OrderBy(t => t.Index).Select(t => t.Name).ToList());
    }

    [Fact]
    public async Task AddOrUpdate_TrackedAlbum_PreservesDateAdded()
    {
        // Regression: re-deriving an existing album must never disturb create-only columns. The old
        // SetValues-from-detached path could clobber DateAdded; mutating the tracked entity cannot.
        var original = new DateTime(2024, 3, 1, 0, 0, 0, DateTimeKind.Utc);
        var album = Album("Stamped", dateAdded: original);
        await SeedAsync(album);

        await using (var context = NewContext())
        {
            var repo = new AlbumRepository(context);
            var tracked = await repo.GetTrackedAlbumByIdAsync(album.Id);
            tracked!.Name = "Restamped";
            await repo.AddOrUpdateAsync(tracked);
            await context.SaveChangesAsync();
        }

        await using var verify = NewContext();
        var loaded = await new AlbumRepository(verify).GetAlbumByIdReadOnlyAsync(album.Id);
        Assert.Equal(original, loaded!.DateAdded);
    }

    // ── Artist de-duplication ────────────────────────────────────────────────────

    [Fact]
    public async Task AddOrUpdate_SameArtistTwice_ReusesOneArtistRow()
    {
        // Arrange
        await SeedAsync(Album("First", "Shared Artist"), Album("Second", "Shared Artist"));

        // Act
        await using var context = NewContext();
        var artists = await context.Set<ArtistEntity>()
            .Where(a => a.Name == "Shared Artist")
            .ToListAsync();

        // Assert
        Assert.Single(artists);
    }

    // ── Lookups ──────────────────────────────────────────────────────────────────

    [Fact]
    public async Task GetAlbumsByIds_EmptyInput_ReturnsEmptyWithoutQuerying()
    {
        // Arrange / Act
        await using var context = NewContext();
        var result = await new AlbumRepository(context).GetAlbumsByIdsWithTracksAsync([]);

        // Assert
        Assert.Empty(result);
    }

    // ── Pool-scoped read (deep-loudness enumeration) ─────────────────────────────

    // Analysing one pool must not load every album in the library; the pool filter runs in the query, so an
    // album in another pool never comes back. This is what stops a re-scan materialising the whole library.
    [Fact]
    public async Task GetAlbumsInPools_ReturnsOnlyAlbumsInTheRequestedPools()
    {
        // Arrange
        var poolA = MediaPoolId.Generate();
        var poolB = MediaPoolId.Generate();
        var inA = Album("In A");
        inA.MediaPoolId = poolA;
        var alsoA = Album("Also A");
        alsoA.MediaPoolId = poolA;
        var inB = Album("In B");
        inB.MediaPoolId = poolB;
        await SeedAsync(inA, alsoA, inB);

        // Act
        await using var context = NewContext();
        var albums = await new AlbumRepository(context).GetAlbumsInPoolsWithTracksAsync([poolA]);

        // Assert
        Assert.Equal(["Also A", "In A"], albums.Select(a => a.Name).OrderBy(n => n));
        Assert.DoesNotContain(albums, a => a.Name == "In B");
    }

    [Fact]
    public async Task GetAlbumsInPools_EmptyInput_ReturnsEmptyWithoutQuerying()
    {
        // Arrange
        var album = Album("Solo");
        album.MediaPoolId = MediaPoolId.Generate();
        await SeedAsync(album);

        // Act / Assert
        await using var context = NewContext();
        Assert.Empty(await new AlbumRepository(context).GetAlbumsInPoolsWithTracksAsync([]));
    }

    // The media-pool delete confirmation totals a pool's tracks (CountTracksInPoolAsync) and its cascade
    // deletes that pool's albums (GetAlbumIdsInPoolAsync) — both must see only the requested pool.
    [Fact]
    public async Task CountTracks_And_AlbumIds_InPool_SeeOnlyThatPool()
    {
        var poolA = MediaPoolId.Generate();
        var poolB = MediaPoolId.Generate();
        var inA = Album("In A");
        inA.MediaPoolId = poolA;
        inA.Tracks.Add(new TrackEntity("In A/01.flac")
        {
            Name = "One",
            Index = 1
        });
        inA.Tracks.Add(new TrackEntity("In A/02.flac")
        {
            Name = "Two",
            Index = 2
        });
        var inB = Album("In B");
        inB.MediaPoolId = poolB;
        inB.Tracks.Add(new TrackEntity("In B/01.flac")
        {
            Name = "Solo",
            Index = 1
        });
        await SeedAsync(inA, inB);

        await using var context = NewContext();
        var repo = new AlbumRepository(context);

        Assert.Equal(2, await repo.CountTracksInPoolAsync(poolA));
        Assert.Equal(inA.Id, Assert.Single(await repo.GetAlbumIdsInPoolAsync(poolA)));
    }

    // ── Stale-track removal ──────────────────────────────────────────────────────

    [Fact]
    public async Task RemoveStaleTracks_DropsTracksNotInCurrentPaths()
    {
        // Arrange
        var album = Album("Folder");
        album.Tracks.Add(new TrackEntity("Folder/a.flac")
        {
            Name = "A",
            Index = 1
        });
        var stale = new TrackEntity("Folder/gone.flac")
        {
            Name = "Gone",
            Index = 2
        };
        album.Tracks.Add(stale);
        await SeedAsync(album);

        // Act
        await using (var context = NewContext())
        {
            var removed = await new AlbumRepository(context)
                .RemoveStaleTracksAsync(album.Id, ["Folder/a.flac"]);
            Assert.Contains(stale.Id, removed);
            await context.SaveChangesAsync();
        }

        // Assert
        await using var verify = NewContext();
        var loaded = await new AlbumRepository(verify).GetAlbumByIdReadOnlyAsync(album.Id);
        Assert.Single(loaded!.Tracks);
        Assert.Equal("A", loaded.Tracks[0].Name);
    }

    // ── Single-track updates ─────────────────────────────────────────────────────

    [Fact]
    public async Task UpdateTrackDuration_PersistsNewDuration()
    {
        // Arrange
        var album = Album("Durations");
        var track = new TrackEntity("Durations/t.flac")
        {
            Name = "T",
            Index = 1
        };
        album.Tracks.Add(track);
        await SeedAsync(album);

        // Act
        await using (var context = NewContext())
        {
            await new AlbumRepository(context).UpdateTrackDurationAsync(track.Id, TimeSpan.FromSeconds(212));
            await context.SaveChangesAsync();
        }

        // Assert
        await using var verify = NewContext();
        var loaded = await new AlbumRepository(verify).GetAlbumByIdReadOnlyAsync(album.Id);
        Assert.Equal(TimeSpan.FromSeconds(212), loaded!.Tracks[0].Duration);
    }

    [Fact]
    public async Task UpdateTrackDetails_PersistsNameIndexDiscAndRecordingId()
    {
        // Arrange
        var album = Album("Details");
        var track = new TrackEntity("Details/t.flac")
        {
            Name = "Old",
            Index = 1,
            DiscNumber = 1
        };
        album.Tracks.Add(track);
        await SeedAsync(album);

        // Act
        await using (var context = NewContext())
        {
            await new AlbumRepository(context)
                .UpdateTrackDetailsAsync(track.Id, "New", 3, 2, "rec-42");
            await context.SaveChangesAsync();
        }

        // Assert
        await using var verify = NewContext();
        var loaded = (await new AlbumRepository(verify).GetAlbumByIdReadOnlyAsync(album.Id))!.Tracks[0];
        Assert.Equal("New", loaded.Name);
        Assert.Equal(3, loaded.Index);
        Assert.Equal(2, loaded.DiscNumber);
        Assert.Equal("rec-42", loaded.MbRecordingId);
    }

    [Fact]
    public async Task UpdateTrackDetails_NullRecordingId_LeavesExistingRecordingIdIntact()
    {
        // Regression: a plain metadata save (no sidecar) must not wipe a recording id already on the row
        // from a scan import. UpdateTrackDetailsAsync only stamps the id when one is supplied.
        var album = Album("Keep");
        var track = new TrackEntity("Keep/t.flac")
        {
            Name = "T",
            Index = 1,
            MbRecordingId = "rec-keep"
        };
        album.Tracks.Add(track);
        await SeedAsync(album);

        // Act — update details with a null recording id.
        await using (var context = NewContext())
        {
            await new AlbumRepository(context)
                .UpdateTrackDetailsAsync(track.Id, "Renamed", 1, 1, null);
            await context.SaveChangesAsync();
        }

        // Assert — the name changed but the existing recording id survived.
        await using var verify = NewContext();
        var loaded = (await new AlbumRepository(verify).GetAlbumByIdReadOnlyAsync(album.Id))!.Tracks[0];
        Assert.Equal("Renamed", loaded.Name);
        Assert.Equal("rec-keep", loaded.MbRecordingId);
    }

    // ── Delete ───────────────────────────────────────────────────────────────────

    [Fact]
    public async Task DeleteAlbum_RemovesAlbumAndReturnsItsTrackIds()
    {
        // Arrange
        var album = Album("Doomed");
        var track = new TrackEntity("Doomed/t.flac")
        {
            Name = "T",
            Index = 1
        };
        album.Tracks.Add(track);
        await SeedAsync(album);

        // Act
        await using (var context = NewContext())
        {
            var removed = await new AlbumRepository(context).DeleteAlbumAsync(album.Id);
            Assert.Contains(track.Id, removed);
            await context.SaveChangesAsync();
        }

        // Assert
        await using var verify = NewContext();
        Assert.Null(await new AlbumRepository(verify).GetTrackedAlbumByIdAsync(album.Id));
    }

    private AlbumContext NewContext()
        => new(_options);

    [Fact]
    public async Task AddOrUpdate_RebuildsGenreIndexFromAlbumGenres()
    {
        // Arrange — a new album with two genres populates the index.
        var album = Album("Mix");
        album.Genres = ["Rock", "Pop"];
        await SeedAsync(album);

        await using (var read = NewContext())
        {
            var rows = await read.Set<GenreEntity>()
                .Where(g => g.AlbumId == album.Id).Select(g => g.Name).OrderBy(n => n).ToListAsync();
            Assert.Equal(["Pop", "Rock"], rows);
        }

        // Act — re-save the same album with a different genre set; the index must be rebuilt, not appended.
        await using (var context = NewContext())
        {
            var repo = new AlbumRepository(context);
            var tracked = await context.Set<AlbumEntity>().FirstAsync(a => a.Id == album.Id);
            tracked.Artist = "Various";
            tracked.Genres = ["Jazz"];
            await repo.AddOrUpdateAsync(tracked);
            await context.SaveChangesAsync();
        }

        // Assert — only the new genre remains.
        await using var verify = NewContext();
        var after = await verify.Set<GenreEntity>()
            .Where(g => g.AlbumId == album.Id).Select(g => g.Name).ToListAsync();
        Assert.Equal(["Jazz"], after);
    }

    [Fact]
    public async Task GetAlbumVersion_ReturnsCurrentToken_AndNullWhenMissing()
    {
        // Arrange
        var album = Album("Mix");
        await SeedAsync(album);

        // Act / Assert — returns the stored token, and null for an unknown album.
        await using var context = NewContext();
        var repo = new AlbumRepository(context);
        var version = await repo.GetAlbumVersionAsync(album.Id);
        Assert.NotNull(version);
        Assert.NotEqual(Guid.Empty, version);
        Assert.Null(await repo.GetAlbumVersionAsync(AlbumId.Generate()));
    }

    [Fact]
    public async Task ExpectVersion_StaleVersion_ThrowsConcurrencyException()
    {
        // Arrange — load the album; capture the version a "second editor" still holds.
        var album = Album("Mix");
        await SeedAsync(album);
        Guid staleVersion;
        await using (var read = NewContext())
        {
            staleVersion = (await new AlbumRepository(read).GetTrackedAlbumByIdAsync(album.Id))!.Version;
        }

        Assert.NotEqual(Guid.Empty, staleVersion);

        // A first writer makes a genuine change, moving the row to a new version.
        await using (var context = NewContext())
        {
            var repo = new AlbumRepository(context);
            var tracked = await context.Set<AlbumEntity>().FirstAsync(a => a.Id == album.Id);
            tracked.Year = 1999;
            await repo.AddOrUpdateAsync(tracked);
            await context.SaveChangesAsync();
        }

        // Act / Assert — the second editor saves against the stale version and is rejected.
        await using (var context = NewContext())
        {
            var repo = new AlbumRepository(context);
            var tracked = await context.Set<AlbumEntity>().FirstAsync(a => a.Id == album.Id);
            tracked.Artist = "Loser";
            await repo.StageEditAsync(tracked, staleVersion);
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => context.SaveChangesAsync());
        }
    }

    [Fact]
    public async Task ExpectVersion_MatchingVersion_SucceedsAndBumps()
    {
        // Arrange
        var album = Album("Mix");
        await SeedAsync(album);
        Guid loaded;
        await using (var read = NewContext())
        {
            loaded = (await new AlbumRepository(read).GetTrackedAlbumByIdAsync(album.Id))!.Version;
        }

        // Act — make a genuine change and save against the current version.
        await using (var context = NewContext())
        {
            var repo = new AlbumRepository(context);
            var tracked = await context.Set<AlbumEntity>().FirstAsync(a => a.Id == album.Id);
            tracked.Year = 1999;
            await repo.StageEditAsync(tracked, loaded);
            await context.SaveChangesAsync();
        }

        // Assert — succeeded and the stored version moved on.
        await using var verify = NewContext();
        var after = (await new AlbumRepository(verify).GetTrackedAlbumByIdAsync(album.Id))!.Version;
        Assert.NotEqual(loaded, after);
        Assert.NotEqual(Guid.Empty, after);
    }

    [Fact]
    public async Task AddOrUpdate_UnchangedAlbum_KeepsItsVersion_WhileAnotherAlbumHasStagedChanges()
    {
        // Arrange — two albums committed earlier; the second is then loaded again, unchanged.
        var edited = Album("Edited");
        var untouched = Album("Untouched");
        await SeedAsync(edited);
        await SeedAsync(untouched);
        var versionBefore = untouched.Version;

        // Act — one context stages a genuine edit to the first album, then re-stages the second as-is.
        await using (var context = NewContext())
        {
            var repo = new AlbumRepository(context);
            var first = (await repo.GetTrackedAlbumByIdAsync(edited.Id))!;
            first.Year = 1999;
            await repo.AddOrUpdateAsync(first);

            var second = (await repo.GetTrackedAlbumByIdAsync(untouched.Id))!;
            await repo.AddOrUpdateAsync(second);
            await context.SaveChangesAsync();
        }

        // Assert — only the album that changed moves to a new version; the other holds the one writers loaded.
        await using var verify = NewContext();
        var after = (await new AlbumRepository(verify).GetTrackedAlbumByIdAsync(untouched.Id))!.Version;
        Assert.Equal(versionBefore, after);
    }

    [Fact]
    public async Task AddOrUpdate_RebuildsGenreIndex_WithOverlappingGenres()
    {
        // Arrange — the common editor-resave case: some genres stay, some change. The rebuild deletes
        // and re-adds the same (AlbumId, Name) key for the unchanged ones, which must not trip the
        // change tracker, and must commit atomically with the album row.
        var album = Album("Mix");
        album.Genres = ["Rock", "Pop"];
        await SeedAsync(album);

        await using (var context = NewContext())
        {
            var repo = new AlbumRepository(context);
            var tracked = await context.Set<AlbumEntity>().FirstAsync(a => a.Id == album.Id);
            tracked.Artist = "Various";
            tracked.Genres = ["Rock", "Jazz"]; // Rock overlaps, Pop drops, Jazz added
            await repo.AddOrUpdateAsync(tracked);
            await context.SaveChangesAsync();
        }

        await using var verify = NewContext();
        var names = await verify.Set<GenreEntity>()
            .Where(g => g.AlbumId == album.Id).Select(g => g.Name).OrderBy(n => n).ToListAsync();
        Assert.Equal(["Jazz", "Rock"], names);
    }

    [Fact]
    public async Task DeleteAlbum_RemovesItsGenreIndexRows()
    {
        // Arrange — an album with genres, indexed on save.
        var album = Album("Doomed");
        album.Genres = ["Rock", "Pop"];
        await SeedAsync(album);

        // Act — delete it.
        await using (var context = NewContext())
        {
            await new AlbumRepository(context).DeleteAlbumAsync(album.Id);
            await context.SaveChangesAsync();
        }

        // Assert — no orphaned genre-index rows survive the delete (no FK cascade enforced in SQLite).
        await using var verify = NewContext();
        var rows = await verify.Set<GenreEntity>().Where(g => g.AlbumId == album.Id).ToListAsync();
        Assert.Empty(rows);
    }

    // ── Streaming reconcile source ───────────────────────────────────────────────

    [Fact]
    public async Task GetAllAlbumsWithTracksAsyncEnumerable_StreamsAlbumsWithTracksAndArtist()
    {
        var paranoid = Album("Paranoid", "Black Sabbath");
        paranoid.Tracks.Add(new TrackEntity("war-pigs.flac")
        {
            Name = "War Pigs"
        });
        paranoid.Tracks.Add(new TrackEntity("iron-man.flac")
        {
            Name = "Iron Man"
        });
        var berlin = Album("Berlin", "Lou Reed");
        berlin.Tracks.Add(new TrackEntity("berlin.flac")
        {
            Name = "Berlin"
        });
        await SeedAsync(paranoid, berlin);

        await using var context = NewContext();
        var repo = new AlbumRepository(context);

        var byName = new Dictionary<string, AlbumEntity>();
        await foreach (var album in repo.GetAllAlbumsWithTracksAsyncEnumerable())
        {
            byName[album.Name] = album;
        }

        Assert.Equal(2, byName.Count);
        Assert.Equal("Black Sabbath", byName["Paranoid"].Artist); // ArtistRef projected onto Artist
        Assert.Equal(["Iron Man", "War Pigs"], byName["Paranoid"].Tracks.Select(t => t.Name).OrderBy(n => n));
        Assert.Equal(["Berlin"], byName["Berlin"].Tracks.Select(t => t.Name));
    }

    private async Task SeedAsync(params AlbumEntity[] albums)
    {
        await using var context = NewContext();
        var repo = new AlbumRepository(context);
        foreach (var album in albums)
        {
            await repo.AddOrUpdateAsync(album);
        }

        await context.SaveChangesAsync();
    }

    private static AlbumEntity Album(string name, string artist = "Various", uint year = 2000, DateTime dateAdded = default)
        => new(name, artist, year)
        {
            DateAdded = dateAdded
        };

    private async Task<List<string>> SortedNamesAsync(AlbumSortMode mode, bool descending)
    {
        await using var context = NewContext();
        var repo = new AlbumRepository(context);
        var names = new List<string>();
        await foreach (var album in repo.GetAllAlbumSummariesAsyncEnumerable(mode, descending))
        {
            names.Add(album.Name);
        }

        return names;
    }
}