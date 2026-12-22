// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Infrastructure.Data;
using Aurena.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Playlists.Plugin.Data.Models;
using Playlists.Plugin.Data.Repository;
using Playlists.Plugin.Events;
using Playlists.Plugin.Remote;
using Playlists.Plugin.Services;
using Playlists.Plugin.SmartPlaylists;

namespace Playlists.Plugin.Tests;

// Characterises the read side of the previously-reported RefreshAsync-vs-SearchPlaylists race: what the
// remote search provider reports when it reads the PlaylistMediaLibrary cache. The cache now hands out
// immutable snapshots (the race fix), so these lock that the name filter and the "N tracks" count read
// correctly off the frozen snapshot — the reader never touches a live, mutating track list.
//
// A DB-backed library is built the same way the app wires it (scoped PlaylistContext + repository + unit
// of work over one shared in-memory SQLite connection). The cache is populated the way the app populates
// it — by publishing AddPlaylistEvent, which SyncBus drives through the library's handler to completion.
public sealed class PlaylistRemoteSearchProviderTests : IDisposable
{
    private readonly SyncBus _bus = new();
    private readonly SqliteConnection _connection;
    private readonly PlaylistMediaLibrary _library;
    private readonly ServiceProvider _provider;

    public PlaylistRemoteSearchProviderTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();

        var services = new ServiceCollection();
        services.AddDbContext<PlaylistContext>(o => o.UseSqlite(_connection));
        services.AddScoped<PlaylistRepository>();
        services.AddUnitOfWork<PlaylistContext>();
        _provider = services.BuildServiceProvider();

        using (var scope = _provider.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<PlaylistContext>().Database.EnsureCreated();
        }

        _library = new PlaylistMediaLibrary(
            _provider.GetRequiredService<IServiceScopeFactory>(),
            _bus,
            Substitute.For<ISmartPlaylistEngine>(),
            new BuiltInSmartPlaylists(),
            Substitute.For<ILogger<PlaylistMediaLibrary>>());
    }

    public void Dispose()
    {
        _provider.Dispose();
        _connection.Dispose();
    }

    // Populates the library cache through its own AddPlaylistEvent handler, exactly as the app does.
    private Playlist AddPlaylist(string name, int trackCount)
    {
        var playlist = new Playlist(name);
        for (var i = 0; i < trackCount; i++)
        {
            playlist.PlaylistTracks.Add(new PlaylistTrack(SharedTestData.Source, $"track-{name}-{i}")
            {
                Index = i,
                Name = $"Track {i}"
            });
        }

        _bus.Publish(new AddPlaylistEvent(PlaylistSnapshot.From(playlist).ToWrite()));
        return playlist;
    }

    [Fact]
    public void SearchPlaylists_matches_names_case_insensitively()
    {
        AddPlaylist("Summer Mix", 2);
        AddPlaylist("Winter Chill", 1);

        var matches = _library.SearchPlaylists("mix").ToList();

        Assert.Single(matches);
        Assert.Equal("Summer Mix", matches[0].Name);
    }

    [Fact]
    public async Task Provider_reports_each_matching_playlists_track_count()
    {
        var summer = AddPlaylist("Summer Mix", 3);
        AddPlaylist("Winter Chill", 1);

        var results = (await new PlaylistRemoteSearchProvider(_library).SearchAsync("mix")).ToList();

        var result = Assert.Single(results);
        Assert.Equal(summer.CollectionId.ToString(), result.Id);
        Assert.Equal("playlist", result.Type);
        Assert.Equal("Summer Mix", result.Title);
        Assert.Equal("3 tracks", result.Subtitle);
    }

    [Fact]
    public void GetPlaylist_returns_an_immutable_snapshot_of_the_cached_playlist_by_id()
    {
        var playlist = AddPlaylist("Summer Mix", 2);

        // The cache hands out a frozen snapshot, not the live entity — same identity and contents, but a
        // distinct immutable instance the mutable Playlist can never be reached through.
        var cached = _library.GetPlaylist(playlist.Id);
        Assert.IsType<PlaylistSnapshot>(cached);
        Assert.NotSame(playlist, cached);
        Assert.Equal(playlist.CollectionId, cached.CollectionId);
        Assert.Equal(playlist.Name, cached.Name);
        Assert.Equal(playlist.OrderedTracks.Count, cached.OrderedTracks.Count);
    }
}