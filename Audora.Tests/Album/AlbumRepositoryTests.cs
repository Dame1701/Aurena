using Audora.Core.TypedIds;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using AlbumContext = Album.Plugin.Data.Repository.AlbumContext;
using AlbumRepository = Album.Plugin.Data.Repository.AlbumRepository;
using AlbumEntity = Album.Plugin.Data.Models.Album;
using AlbumTrack = Album.Plugin.Data.Models.AlbumTrack;
using Artist = Album.Plugin.Data.Models.Artist;

namespace Audora.Tests.Album;

// Characterizes AlbumRepository.MoveTracksToAlbumAsync — the shadow-FK "Hack-Buster" path that
// reassigns tracks between albums, including "ghost" tracks whose owning album row was deleted.
// Runs against a real SQLite in-memory database (foreign keys off, so a dangling FK can be
// seeded to reproduce the ghost). This is the safety net before any future relationship remodel.
public sealed class AlbumRepositoryTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<AlbumContext> _options;

    public AlbumRepositoryTests()
    {
        // Foreign Keys=False lets us persist a track with a dangling AlbumId (the "ghost").
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();
        _options = new DbContextOptionsBuilder<AlbumContext>()
            .UseSqlite(_connection)
            .Options;

        using var ctx = new AlbumContext(_options);
        ctx.Database.EnsureCreated();
    }

    public void Dispose() => _connection.Dispose();

    private AlbumContext NewContext() => new(_options);

    private static AlbumTrack NewTrack(string name) =>
        new($"/pool/{name}.flac") { Name = name, Index = 1, DiscNumber = 1, MediaPoolId = Guid.NewGuid() };

    private static ArtistId SeedArtist(AlbumContext ctx)
    {
        var artist = new Artist("Artist");
        ctx.Add(artist);
        return artist.Id;
    }

    private static AlbumEntity NewAlbum(ArtistId artistId, string name) =>
        new(name, "Artist", 1, 2000) { ArtistId = artistId };

    private async Task<List<TrackId>> TrackIdsOf(AlbumId albumId)
    {
        await using var ctx = NewContext();
        var album = await ctx.Set<AlbumEntity>()
            .Include(a => a.Tracks)
            .FirstAsync(a => a.Id == albumId);
        return album.Tracks.Select(t => t.Id).ToList();
    }

    [Fact]
    public async Task MoveTracksToAlbumAsync_MovesTrackFromOneAlbumToAnother()
    {
        // Arrange
        AlbumId targetId, sourceId;
        TrackId trackId;
        await using (var ctx = NewContext())
        {
            var artistId = SeedArtist(ctx);
            var target = NewAlbum(artistId, "Target");
            var source = NewAlbum(artistId, "Source");
            var track = NewTrack("song");
            source.Tracks.Add(track);
            ctx.Add(target);
            ctx.Add(source);
            await ctx.SaveChangesAsync();
            (targetId, sourceId, trackId) = (target.Id, source.Id, track.Id);
        }

        // Act
        await using (var ctx = NewContext())
        {
            await new AlbumRepository(ctx).MoveTracksToAlbumAsync(targetId, [trackId]);
        }

        // Assert
        Assert.Contains(trackId, await TrackIdsOf(targetId));
        Assert.Empty(await TrackIdsOf(sourceId));
    }

    [Fact]
    public async Task MoveTracksToAlbumAsync_GhostTrackWithDanglingFk_ReassignsToTarget()
    {
        // Arrange — a track whose owning album no longer exists (dangling shadow FK).
        AlbumId targetId;
        TrackId ghostId;
        await using (var ctx = NewContext())
        {
            var artistId = SeedArtist(ctx);
            var target = NewAlbum(artistId, "Target");
            ctx.Add(target);

            var ghost = NewTrack("ghost");
            ctx.Add(ghost);
            ctx.Entry(ghost).Property("AlbumId").CurrentValue = AlbumId.Generate(); // points at nothing
            await ctx.SaveChangesAsync();
            (targetId, ghostId) = (target.Id, ghost.Id);
        }

        // Act
        await using (var ctx = NewContext())
        {
            await new AlbumRepository(ctx).MoveTracksToAlbumAsync(targetId, [ghostId]);
        }

        // Assert
        Assert.Contains(ghostId, await TrackIdsOf(targetId));
    }

    [Fact]
    public async Task MoveTracksToAlbumAsync_CleanUnassignedTrack_ReassignsToTarget()
    {
        // Arrange — a track with a null shadow FK (never belonged to an album).
        AlbumId targetId;
        TrackId orphanId;
        await using (var ctx = NewContext())
        {
            var artistId = SeedArtist(ctx);
            var target = NewAlbum(artistId, "Target");
            ctx.Add(target);

            var orphan = NewTrack("orphan");
            ctx.Add(orphan);
            await ctx.SaveChangesAsync();
            (targetId, orphanId) = (target.Id, orphan.Id);
        }

        // Act
        await using (var ctx = NewContext())
        {
            await new AlbumRepository(ctx).MoveTracksToAlbumAsync(targetId, [orphanId]);
        }

        // Assert
        Assert.Contains(orphanId, await TrackIdsOf(targetId));
    }

    [Fact]
    public async Task MoveTracksToAlbumAsync_TrackAlreadyInTarget_DoesNotDuplicate()
    {
        // Arrange — the target album is also the track's current (source) album.
        AlbumId targetId;
        TrackId trackId;
        await using (var ctx = NewContext())
        {
            var artistId = SeedArtist(ctx);
            var target = NewAlbum(artistId, "Target");
            var track = NewTrack("song");
            target.Tracks.Add(track);
            ctx.Add(target);
            await ctx.SaveChangesAsync();
            (targetId, trackId) = (target.Id, track.Id);
        }

        // Act
        await using (var ctx = NewContext())
        {
            await new AlbumRepository(ctx).MoveTracksToAlbumAsync(targetId, [trackId]);
        }

        // Assert
        var tracks = await TrackIdsOf(targetId);
        Assert.Equal([trackId], tracks);
    }

    [Fact]
    public async Task MoveTracksToAlbumAsync_MissingTargetAlbum_IsNoOp()
    {
        // Arrange
        AlbumId sourceId;
        TrackId trackId;
        await using (var ctx = NewContext())
        {
            var artistId = SeedArtist(ctx);
            var source = NewAlbum(artistId, "Source");
            var track = NewTrack("song");
            source.Tracks.Add(track);
            ctx.Add(source);
            await ctx.SaveChangesAsync();
            (sourceId, trackId) = (source.Id, track.Id);
        }

        // Act — target id does not exist.
        await using (var ctx = NewContext())
        {
            await new AlbumRepository(ctx).MoveTracksToAlbumAsync(AlbumId.Generate(), [trackId]);
        }

        // Assert — the track stays where it was.
        Assert.Contains(trackId, await TrackIdsOf(sourceId));
    }
}
