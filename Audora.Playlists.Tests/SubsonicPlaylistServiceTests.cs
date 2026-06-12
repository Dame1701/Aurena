using Audora.Core.Abstractions;
using Audora.Core.TypedIds;
using Audora.Infrastructure.Data;
using Audora.Playlists.Models;
using Audora.Playlists.Repository;
using Audora.Playlists.Subsonic;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Audora.Playlists.Tests;

// SubsonicPlaylistService is the embedded Subsonic server's playlist CRUD. It persists through the
// real (in-memory) PlaylistRepository and resolves incoming Subsonic song ids to tracks via the
// registered "album" ITrackSource (substituted here). These tests pin the create/append/delete
// behaviour and the id-parse guards the Subsonic endpoints rely on.
public sealed class SubsonicPlaylistServiceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly ServiceProvider _provider;
    private readonly ITrackSource _albumSource = Substitute.For<ITrackSource>();

    public SubsonicPlaylistServiceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();

        var services = new ServiceCollection();
        services.AddDbContext<PlaylistContext>(o => o.UseSqlite(_connection));
        services.AddUnitOfWork<PlaylistContext>();
        services.AddScoped<PlaylistRepository>();
        _provider = services.BuildServiceProvider();

        using var scope = _provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<PlaylistContext>().Database.EnsureCreated();

        _albumSource.SourceId.Returns("album");
    }

    public void Dispose()
    {
        _provider.Dispose();
        _connection.Dispose();
    }

    private SubsonicPlaylistService CreateService()
    {
        return new SubsonicPlaylistService(_provider.GetRequiredService<IServiceScopeFactory>(), [_albumSource]);
    }

    // Makes the album source resolve each given id to a track carrying that same id, so created
    // playlists end up with predictable PlaylistTrack.TrackId values.
    private void SetupResolvableTracks(params string[] trackIds)
    {
        foreach (var id in trackIds)
        {
            var track = Substitute.For<ITrack>();
            track.SourceId.Returns("album");
            track.Id.Returns(TrackId.Parse(id));
            _albumSource.ResolveAsync(id).Returns(track);
        }
    }

    private async Task<PlaylistId> SeedPlaylistAsync(string name, params string[] trackIds)
    {
        var playlist = new Playlist(name);
        for (var i = 0; i < trackIds.Length; i++)
        {
            playlist.PlaylistTracks.Add(new PlaylistTrack("album", trackIds[i]) { Index = i });
        }

        using var scope = _provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<PlaylistRepository>().AddOrUpdateAsync(playlist);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork<PlaylistContext>>().SaveChangesAsync();
        return playlist.Id;
    }

    // ── GetPlaylists ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task GetPlaylists_MapsNameAndSongCount()
    {
        // Arrange
        await SeedPlaylistAsync("My Mix", TrackId.Generate().ToString(), TrackId.Generate().ToString());

        // Act
        var playlists = await CreateService().GetPlaylistsAsync();

        // Assert
        Assert.Single(playlists);
        Assert.Equal("My Mix", playlists[0].Name);
        Assert.Equal(2, playlists[0].SongCount);
    }

    // ── CreatePlaylist ───────────────────────────────────────────────────────────

    [Fact]
    public async Task CreatePlaylist_ResolvesSongsAndPersists()
    {
        // Arrange
        var t1 = TrackId.Generate().ToString();
        var t2 = TrackId.Generate().ToString();
        SetupResolvableTracks(t1, t2);

        // Act
        var summary = await CreateService().CreatePlaylistAsync("New", [t1, t2]);

        // Assert
        Assert.Equal("New", summary.Name);
        Assert.Equal(2, summary.SongCount);
        await using var verify = _provider.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();
        var stored = await verify.ServiceProvider.GetRequiredService<PlaylistRepository>().GetAllPlaylistsAsync();
        Assert.Single(stored);
        Assert.Equal(2, stored[0].PlaylistTracks.Count);
    }

    [Fact]
    public async Task CreatePlaylist_SkipsUnresolvableSongs()
    {
        // Arrange — only t1 resolves; the unknown id is dropped.
        var t1 = TrackId.Generate().ToString();
        SetupResolvableTracks(t1);
        _albumSource.ResolveAsync("unknown").Returns((ITrack?)null);

        // Act
        var summary = await CreateService().CreatePlaylistAsync("Partial", [t1, "unknown"]);

        // Assert
        Assert.Equal(1, summary.SongCount);
    }

    // ── UpdatePlaylist ───────────────────────────────────────────────────────────

    [Fact]
    public async Task UpdatePlaylist_AppendsTracksAfterExisting()
    {
        // Arrange
        var existingTrack = TrackId.Generate().ToString();
        var playlistId = await SeedPlaylistAsync("Mix", existingTrack);
        var added = TrackId.Generate().ToString();
        SetupResolvableTracks(added);

        // Act
        await CreateService().UpdatePlaylistAsync(playlistId.ToString(), [added]);

        // Assert — the appended track sits after the original, with a continuing index.
        await using var verify = _provider.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();
        var stored = await verify.ServiceProvider.GetRequiredService<PlaylistRepository>()
            .GetPlaylistByIdAsync(playlistId);
        var ordered = stored!.PlaylistTracks.OrderBy(t => t.Index).Select(t => t.TrackId).ToList();
        Assert.Equal([existingTrack, added], ordered);
    }

    [Fact]
    public async Task UpdatePlaylist_InvalidId_IsNoOp()
    {
        // Arrange / Act / Assert — a malformed id must not throw.
        await CreateService().UpdatePlaylistAsync("not-a-playlist-id", [TrackId.Generate().ToString()]);
    }

    [Fact]
    public async Task UpdatePlaylist_UnknownPlaylist_IsNoOp()
    {
        // Arrange / Act / Assert — a valid-format id that no playlist uses must not throw.
        await CreateService().UpdatePlaylistAsync(PlaylistId.Generate().ToString(), []);
    }

    // ── DeletePlaylist ───────────────────────────────────────────────────────────

    [Fact]
    public async Task DeletePlaylist_RemovesIt()
    {
        // Arrange
        var playlistId = await SeedPlaylistAsync("Doomed", TrackId.Generate().ToString());

        // Act
        await CreateService().DeletePlaylistAsync(playlistId.ToString());

        // Assert
        Assert.Empty(await CreateService().GetPlaylistsAsync());
    }

    [Fact]
    public async Task DeletePlaylist_InvalidId_IsNoOp()
    {
        // Arrange / Act / Assert — a malformed id must not throw.
        await CreateService().DeletePlaylistAsync("not-a-playlist-id");
    }
}
