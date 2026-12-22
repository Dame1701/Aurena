// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Aurena.Core.MessageBus;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Aurena.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Playlists.Plugin.Data.Models;
using Playlists.Plugin.Data.Repository;
using Playlists.Plugin.Events;
using Playlists.Plugin.Library;

namespace Playlists.Plugin.Tests;

// PlaylistSource is the playlists plugin's IPlaylistSource — the playlist CRUD seam (consumed today by
// the embedded Subsonic server). It persists through the real (in-memory) PlaylistRepository and resolves
// incoming song ids to tracks via the registered "album" ITrackSource (substituted here). These tests pin
// the create/append/delete behaviour and the id-parse guards consumers rely on.
public sealed class PlaylistSourceTests : IDisposable
{
    private readonly ITrackSource _albumSource = Substitute.For<ITrackSource>();
    private readonly SqliteConnection _connection;
    private readonly IMemoryMessageBus _messageBus = Substitute.For<IMemoryMessageBus>();
    private readonly ServiceProvider _provider;

    private readonly Dictionary<string, ITrack> _resolvable = new();

    public PlaylistSourceTests()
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

        _albumSource.SourceId.Returns(SharedTestData.Source);
    }

    public void Dispose()
    {
        _provider.Dispose();
        _connection.Dispose();
    }

    private PlaylistSource CreateService()
        => new(
            _provider.GetRequiredService<IServiceScopeFactory>(), [_albumSource], _messageBus);

    // Makes the album source resolve each given id to a track carrying that same id, so created
    // playlists end up with predictable PlaylistTrack.TrackId values. The service resolves through the
    // batched ResolveManyAsync, so the fake honours it (returning the registered tracks for the requested
    // ids); the per-id ResolveAsync stub is kept for any single-resolve callers.
    private void SetupResolvableTracks(params string[] trackIds)
    {
        foreach (var id in trackIds)
        {
            var track = Substitute.For<ITrack>();
            track.SourceId.Returns(SharedTestData.Source);
            track.Id.Returns(TrackId.Parse(id));
            _resolvable[id] = track;
            _albumSource.ResolveAsync(id).Returns(track);
        }

        _albumSource.ResolveManyAsync(Arg.Any<IReadOnlyList<string>>()).Returns(ci =>
            ((IReadOnlyList<string>)ci[0])
            .Where(_resolvable.ContainsKey)
            .Select(id => _resolvable[id])
            .ToList());
    }

    private async Task<PlaylistId> SeedPlaylistAsync(string name, params string[] trackIds)
    {
        var playlist = new Playlist(name);
        for (var i = 0; i < trackIds.Length; i++)
        {
            playlist.PlaylistTracks.Add(new PlaylistTrack(SharedTestData.Source, trackIds[i])
            {
                Index = i
            });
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

    // ── GetPlaylist ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task GetPlaylist_ReturnsOrderedSongIds()
    {
        // Arrange
        var t1 = TrackId.Generate().ToString();
        var t2 = TrackId.Generate().ToString();
        var playlistId = await SeedPlaylistAsync("Mix", t1, t2);

        // Act
        var detail = await CreateService().GetPlaylistAsync(playlistId.ToString());

        // Assert — ids returned in playlist order for the host to resolve to full songs.
        Assert.NotNull(detail);
        Assert.Equal("Mix", detail!.Name);
        Assert.Equal([t1, t2], detail.SongIds);
        Assert.Equal(2, detail.SongCount);
    }

    [Fact]
    public async Task GetPlaylist_UnknownOrInvalidId_ReturnsNull()
    {
        Assert.Null(await CreateService().GetPlaylistAsync("not-a-playlist-id"));
        Assert.Null(await CreateService().GetPlaylistAsync(PlaylistId.Generate().ToString()));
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
        var summary = await CreateService().CreatePlaylistAsync(_albumSource.SourceId, "New", [t1, t2]);

        // Assert
        Assert.Equal("New", summary.Name);
        Assert.Equal(2, summary.SongCount);
        await using var verify = _provider.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();
        var stored = await verify.ServiceProvider.GetRequiredService<PlaylistRepository>().GetAllPlaylistsAsync();
        Assert.Single(stored);
        Assert.Equal(2, stored[0].PlaylistTracks.Count);
        // Announces the change so the desktop cache reloads the externally-created playlist.
        _messageBus.Received(1).Publish(Arg.Is<PlaylistChangedExternallyEvent>(ev => ev.Id == stored[0].Id));
    }

    [Fact]
    public async Task CreatePlaylist_SkipsUnresolvableSongs()
    {
        // Arrange — only t1 resolves; the unknown id is dropped.
        var t1 = TrackId.Generate().ToString();
        SetupResolvableTracks(t1);
        _albumSource.ResolveAsync("unknown").Returns((ITrack?)null);

        // Act
        var summary = await CreateService().CreatePlaylistAsync(_albumSource.SourceId, "Partial", [t1, "unknown"]);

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
        await CreateService().UpdatePlaylistAsync(_albumSource.SourceId, playlistId.ToString(), [added]);

        // Assert — the appended track sits after the original, with a continuing index.
        await using var verify = _provider.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();
        var stored = await verify.ServiceProvider.GetRequiredService<PlaylistRepository>()
            .GetPlaylistByIdAsync(playlistId);
        var ordered = stored!.PlaylistTracks.OrderBy(t => t.Index).Select(t => t.TrackId).ToList();
        Assert.Equal([existingTrack, added], ordered);
        _messageBus.Received(1).Publish(Arg.Is<PlaylistChangedExternallyEvent>(ev => ev.Id == playlistId));
    }

    [Fact]
    public async Task UpdatePlaylist_InvalidId_IsNoOp()
    {
        // Arrange / Act / Assert — a malformed id must not throw, and announces nothing.
        await CreateService().UpdatePlaylistAsync(_albumSource.SourceId, "not-a-playlist-id", [TrackId.Generate().ToString()]);
        _messageBus.DidNotReceive().Publish(Arg.Any<PlaylistChangedExternallyEvent>());
    }

    [Fact]
    public async Task UpdatePlaylist_UnknownPlaylist_IsNoOp()
    {
        // Arrange / Act / Assert — a valid-format id that no playlist uses must not throw.
        await CreateService().UpdatePlaylistAsync(_albumSource.SourceId, PlaylistId.Generate().ToString(), []);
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
        _messageBus.Received(1).Publish(Arg.Is<PlaylistChangedExternallyEvent>(ev => ev.Id == playlistId));
    }

    [Fact]
    public async Task DeletePlaylist_InvalidId_IsNoOp()
    {
        // Arrange / Act / Assert — a malformed id must not throw.
        await CreateService().DeletePlaylistAsync("not-a-playlist-id");
    }
}