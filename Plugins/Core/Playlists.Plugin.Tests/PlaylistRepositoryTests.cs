using Aurena.Core.TypedIds;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Playlists.Plugin.Data.Models;
using Playlists.Plugin.Data.Repository;

namespace Playlists.Plugin.Tests;

// Exercises PlaylistRepository against a real (in-memory) SQLite database. The shared open
// connection keeps the schema alive across the throwaway DbContext instances each call uses, so
// AsNoTracking reads observe what previous writes committed — the same pattern the album tests use.
public sealed class PlaylistRepositoryTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<PlaylistContext> _options;

    public PlaylistRepositoryTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();
        _options = new DbContextOptionsBuilder<PlaylistContext>()
            .UseSqlite(_connection)
            .Options;

        using var context = new PlaylistContext(_options);
        context.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _connection.Dispose();
    }

    // A fresh context per call mimics the scoped lifetime the repository sees in the app and proves
    // reads come from the database, not an in-memory identity-map left over from the write.
    private PlaylistContext NewContext()
        => new(_options);

    private async Task<Playlist> SeedPlaylistAsync(string name, params string[] trackIds)
    {
        var playlist = new Playlist(name);
        for (var i = 0; i < trackIds.Length; i++)
        {
            playlist.PlaylistTracks.Add(new PlaylistTrack(Aurena.Testing.SharedTestData.Source, trackIds[i])
            {
                Index = i
            });
        }

        await using var context = NewContext();
        await new PlaylistRepository(context).AddOrUpdateAsync(playlist);
        await context.SaveChangesAsync();
        return playlist;
    }

    // ── Insert ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task AddOrUpdate_InsertsNewPlaylistWithTracks()
    {
        // Arrange
        var seeded = await SeedPlaylistAsync("My Mix", "t1", "t2", "t3");

        // Act
        await using var context = NewContext();
        var loaded = await new PlaylistRepository(context).GetPlaylistByIdAsync(seeded.Id);

        // Assert
        Assert.NotNull(loaded);
        Assert.Equal("My Mix", loaded!.Name);
        Assert.Equal(3, loaded.PlaylistTracks.Count);
    }

    // ── Update / track reconciliation ───────────────────────────────────────────

    [Fact]
    public async Task AddOrUpdate_ExistingPlaylist_AddsRemovesAndReindexesTracks()
    {
        // Arrange — drop t2, keep t1 and t3, append a brand-new t4, and renumber.
        var seeded = await SeedPlaylistAsync("Mix", "t1", "t2", "t3");
        var kept1 = seeded.PlaylistTracks.Single(t => t.TrackId == "t1");
        var kept3 = seeded.PlaylistTracks.Single(t => t.TrackId == "t3");
        var revised = new Playlist("Mix")
        {
            Id = seeded.Id
        };
        revised.PlaylistTracks.Add(new PlaylistTrack(Aurena.Testing.SharedTestData.Source, "t1")
        {
            Id = kept1.Id,
            Index = 0
        });
        revised.PlaylistTracks.Add(new PlaylistTrack(Aurena.Testing.SharedTestData.Source, "t3")
        {
            Id = kept3.Id,
            Index = 1
        });
        revised.PlaylistTracks.Add(new PlaylistTrack(Aurena.Testing.SharedTestData.Source, "t4")
        {
            Index = 2
        });

        // Act
        await using (var context = NewContext())
        {
            await new PlaylistRepository(context).AddOrUpdateAsync(revised);
            await context.SaveChangesAsync();
        }

        // Assert
        await using var read = NewContext();
        var loaded = await new PlaylistRepository(read).GetPlaylistByIdAsync(seeded.Id);
        var trackIds = loaded!.PlaylistTracks.OrderBy(t => t.Index).Select(t => t.TrackId).ToList();
        Assert.Equal(["t1", "t3", "t4"], trackIds);
        // The kept track retained its identity rather than being recreated.
        Assert.Contains(loaded.PlaylistTracks, t => t.Id == kept1.Id);
    }

    [Fact]
    public async Task AddOrUpdate_ExistingPlaylist_UpdatesScalarFields()
    {
        // Arrange
        var seeded = await SeedPlaylistAsync("Original");
        var revised = new Playlist("Renamed")
        {
            Id = seeded.Id,
            ArtworkPath = "cover.jpg"
        };

        // Act
        await using (var context = NewContext())
        {
            await new PlaylistRepository(context).AddOrUpdateAsync(revised);
            await context.SaveChangesAsync();
        }

        // Assert
        await using var read = NewContext();
        var loaded = await new PlaylistRepository(read).GetPlaylistByIdAsync(seeded.Id);
        Assert.Equal("Renamed", loaded!.Name);
        Assert.Equal("cover.jpg", loaded.ArtworkPath);
    }

    // ── Optimistic concurrency ───────────────────────────────────────────────────

    [Fact]
    public async Task AddOrUpdate_StaleVersion_ThrowsConcurrencyException()
    {
        // Arrange — both "clients" load the playlist at the same version.
        var seeded = await SeedPlaylistAsync("Mix", "t1", "t2");
        Assert.NotEqual(Guid.Empty, seeded.Version);

        // Client A saves first and moves the row to a new version.
        var clientA = new Playlist("Mix (A)")
        {
            Id = seeded.Id,
            Version = seeded.Version
        };
        await using (var context = NewContext())
        {
            await new PlaylistRepository(context).AddOrUpdateAsync(clientA);
            await context.SaveChangesAsync();
        }

        // Act / Assert — client B still holds the original version and must be rejected.
        var clientB = new Playlist("Mix (B)")
        {
            Id = seeded.Id,
            Version = seeded.Version
        };
        await using (var context = NewContext())
        {
            await new PlaylistRepository(context).AddOrUpdateAsync(clientB);
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => context.SaveChangesAsync());
        }

        // The winning edit survived intact.
        await using var read = NewContext();
        var loaded = await new PlaylistRepository(read).GetPlaylistByIdAsync(seeded.Id);
        Assert.Equal("Mix (A)", loaded!.Name);
    }

    [Fact]
    public async Task AddOrUpdate_MatchingVersion_SucceedsAndBumpsVersion()
    {
        // Arrange
        var seeded = await SeedPlaylistAsync("Mix", "t1");
        var revised = new Playlist("Mix v2")
        {
            Id = seeded.Id,
            Version = seeded.Version
        };

        // Act
        await using (var context = NewContext())
        {
            await new PlaylistRepository(context).AddOrUpdateAsync(revised);
            await context.SaveChangesAsync();
        }

        // Assert — the persist stamped a fresh version and wrote it back onto the caller's copy.
        Assert.NotEqual(seeded.Version, revised.Version);
        Assert.NotEqual(Guid.Empty, revised.Version);
    }

    [Fact]
    public async Task AddOrUpdate_EmptyVersion_SkipsCheckForLegacyRows()
    {
        // Arrange — a caller that carries no version (e.g. a row created before the token existed)
        // opts out of the check rather than always conflicting, and still gets a fresh version.
        var seeded = await SeedPlaylistAsync("Legacy");
        var revised = new Playlist("Legacy renamed")
        {
            Id = seeded.Id,
            Version = Guid.Empty
        };

        // Act
        await using (var context = NewContext())
        {
            await new PlaylistRepository(context).AddOrUpdateAsync(revised);
            await context.SaveChangesAsync();
        }

        // Assert
        Assert.NotEqual(Guid.Empty, revised.Version);
        await using var read = NewContext();
        var loaded = await new PlaylistRepository(read).GetPlaylistByIdAsync(seeded.Id);
        Assert.Equal("Legacy renamed", loaded!.Name);
    }

    // ── Queries ──────────────────────────────────────────────────────────────────

    [Fact]
    public async Task GetAll_ReturnsEveryPlaylist()
    {
        // Arrange
        await SeedPlaylistAsync("A");
        await SeedPlaylistAsync("B");

        // Act
        await using var context = NewContext();
        var all = await new PlaylistRepository(context).GetAllPlaylistsAsync();

        // Assert
        Assert.Equal(2, all.Count);
    }

    [Fact]
    public async Task GetAllAsyncEnumerable_IsOrderedByName()
    {
        // Arrange
        await SeedPlaylistAsync("Zebra");
        await SeedPlaylistAsync("Apple");
        await SeedPlaylistAsync("Mango");

        // Act
        await using var context = NewContext();
        var names = new List<string>();
        await foreach (var p in new PlaylistRepository(context).GetAllPlaylistsAsyncEnumerable())
        {
            names.Add(p.Name);
        }

        // Assert
        Assert.Equal(["Apple", "Mango", "Zebra"], names);
    }

    [Fact]
    public async Task FindByName_ReturnsMatch_AndNullWhenAbsent()
    {
        // Arrange
        await SeedPlaylistAsync("Findable");

        // Act / Assert
        await using var context = NewContext();
        var repo = new PlaylistRepository(context);
        Assert.NotNull(await repo.FindPlaylistByNameAsync("Findable"));
        Assert.Null(await repo.FindPlaylistByNameAsync("Nope"));
    }

    // ── Cross-playlist track removal ─────────────────────────────────────────────

    [Fact]
    public async Task RemoveTracksFromAllPlaylists_RemovesMatchesAndReportsAffected()
    {
        // Arrange — PlaylistTrack.TrackId stores the string form of a TrackId, so the removal must
        // round-trip through real ids (the repository matches on TrackId.ToString()).
        var target = TrackId.Generate();
        var keep = TrackId.Generate();
        var other = TrackId.Generate();
        var withTarget = await SeedPlaylistAsync("HasTarget", keep.ToString(), target.ToString());
        var withoutTarget = await SeedPlaylistAsync("NoTarget", other.ToString());

        // Act
        await using var context = NewContext();
        var affected = await new PlaylistRepository(context).RemoveTracksFromAllPlaylistsAsync([target]);
        await context.SaveChangesAsync();

        // Assert
        Assert.Contains(withTarget.Id, affected);
        Assert.DoesNotContain(withoutTarget.Id, affected);
        await using var read = NewContext();
        var reloaded = await new PlaylistRepository(read).GetPlaylistByIdAsync(withTarget.Id);
        Assert.DoesNotContain(reloaded!.PlaylistTracks, t => t.TrackId == target.ToString());
        Assert.Single(reloaded.PlaylistTracks); // only the kept track remains
    }

    [Fact]
    public async Task RemoveTracksFromAllPlaylists_RemovesAcrossPlaylists_AndKeepsOtherTracks()
    {
        // Arrange — a track shared by two playlists, each of which also has tracks that must survive.
        var shared = TrackId.Generate();
        var keepA = TrackId.Generate();
        var keepB = TrackId.Generate();
        var untouched = TrackId.Generate();
        var a = await SeedPlaylistAsync("A", keepA.ToString(), shared.ToString());
        var b = await SeedPlaylistAsync("B", shared.ToString(), keepB.ToString());
        var c = await SeedPlaylistAsync("C", untouched.ToString());

        // Act
        await using var context = NewContext();
        var affected = await new PlaylistRepository(context).RemoveTracksFromAllPlaylistsAsync([shared]);
        await context.SaveChangesAsync();

        // Assert — both playlists holding the shared track are reported, the third is not.
        Assert.Equal(2, affected.Count);
        Assert.Contains(a.Id, affected);
        Assert.Contains(b.Id, affected);
        Assert.DoesNotContain(c.Id, affected);

        // The shared track is gone from both, the other tracks remain.
        await using var read = NewContext();
        var repo = new PlaylistRepository(read);
        var reloadedA = await repo.GetPlaylistByIdAsync(a.Id);
        var reloadedB = await repo.GetPlaylistByIdAsync(b.Id);
        Assert.Equal([keepA.ToString()], reloadedA!.PlaylistTracks.Select(t => t.TrackId));
        Assert.Equal([keepB.ToString()], reloadedB!.PlaylistTracks.Select(t => t.TrackId));
    }

    // ── Denormalised display columns ─────────────────────────────────────────────

    [Fact]
    public async Task AddOrUpdate_PersistsAndRoundTripsDisplayColumns()
    {
        // Arrange — a row carrying full display facts (the shape Describing produces).
        var playlist = new Playlist("Mix");
        playlist.PlaylistTracks.Add(new PlaylistTrack(Aurena.Testing.SharedTestData.Source, "t1")
        {
            Index = 0,
            Name = "War Pigs",
            ArtistName = "Black Sabbath",
            AlbumName = "Paranoid",
            DurationTicks = TimeSpan.FromMinutes(7).Ticks,
            TrackNumber = 1
        });

        await using (var context = NewContext())
        {
            await new PlaylistRepository(context).AddOrUpdateAsync(playlist);
            await context.SaveChangesAsync();
        }

        // Act
        await using var read = NewContext();
        var loaded = await new PlaylistRepository(read).GetPlaylistByIdAsync(playlist.Id);

        // Assert — the columns survive the round trip, so the row renders without resolution.
        var track = Assert.Single(loaded!.PlaylistTracks);
        Assert.Equal("War Pigs", track.Name);
        Assert.Equal("Black Sabbath", track.ArtistName);
        Assert.Equal("Paranoid", track.AlbumName);
        Assert.Equal(TimeSpan.FromMinutes(7).Ticks, track.DurationTicks);
        Assert.Equal(1, track.TrackNumber);
    }

    [Fact]
    public async Task BackfillQuery_ReturnsOnlyPlaylistsWithUndescribedRows()
    {
        // Arrange — one playlist with a described row, one with an empty-Name row.
        var described = new Playlist("Described");
        described.PlaylistTracks.Add(new PlaylistTrack(Aurena.Testing.SharedTestData.Source, "t1")
        {
            Index = 0,
            Name = "Has Name"
        });
        var bare = await SeedPlaylistAsync("Bare", "t2"); // SeedPlaylistAsync leaves Name empty

        await using (var context = NewContext())
        {
            await new PlaylistRepository(context).AddOrUpdateAsync(described);
            await context.SaveChangesAsync();
        }

        // Act
        await using var read = NewContext();
        var needsBackfill = await new PlaylistRepository(read).GetPlaylistsNeedingDisplayBackfillAsync();

        // Assert — only the playlist with an empty-Name row is returned.
        Assert.Equal([bare.Id], needsBackfill.Select(p => p.Id));
    }

    // ── Delete ───────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Delete_RemovesThePlaylist()
    {
        // Arrange
        var seeded = await SeedPlaylistAsync("Doomed", "t1");

        // Act
        await using (var context = NewContext())
        {
            await new PlaylistRepository(context).DeletePlaylistAsync(seeded.Id);
            await context.SaveChangesAsync();
        }

        // Assert
        await using var read = NewContext();
        Assert.Null(await new PlaylistRepository(read).GetPlaylistByIdAsync(seeded.Id));
    }

    [Fact]
    public async Task Delete_UnknownId_IsNoOp()
    {
        // Arrange / Act / Assert — deleting a playlist that does not exist must not throw.
        await using var context = NewContext();
        await new PlaylistRepository(context).DeletePlaylistAsync(PlaylistId.Generate());
    }
}