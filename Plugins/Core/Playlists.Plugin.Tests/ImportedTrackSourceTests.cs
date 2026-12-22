// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Playlists.Plugin.Data.Models;
using Playlists.Plugin.Data.Repository;
using Playlists.Plugin.Library;

namespace Playlists.Plugin.Tests;

// ImportedTrackSource is the ITrackSource that makes an imported-playlist row playable: it resolves the row
// back to a LinkedTrack carrying the absolute path stored on it (the seam AudioPlayService, export and
// Subsonic all use). These tests pin that resolution and its guards.
public sealed class ImportedTrackSourceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly ServiceProvider _provider;

    public ImportedTrackSourceTests()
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
    }

    public void Dispose()
    {
        _provider.Dispose();
        _connection.Dispose();
    }

    private ImportedTrackSource CreateSource()
        => new(_provider.GetRequiredService<IServiceScopeFactory>());

    private string SeedImportedRow(string filePath, string name = "Track", string artist = "Artist")
    {
        var trackId = TrackId.Generate().ToString();
        var playlist = new Playlist("Imported")
        {
            ImportedFromPath = "/some/Mix.m3u8"
        };
        playlist.PlaylistTracks.Add(new PlaylistTrack(ImportedTrackSource.Source, trackId)
        {
            Index = 0,
            Name = name,
            ArtistName = artist,
            DurationTicks = TimeSpan.FromSeconds(120).Ticks,
            LinkedFilePath = filePath
        });

        using var scope = _provider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PlaylistContext>();
        context.Add(playlist);
        context.SaveChanges();

        return trackId;
    }

    [Fact]
    public void SourceId_is_the_stable_imported_source()
        => Assert.Equal(ImportedTrackSource.Source, CreateSource().SourceId);

    [Fact]
    public async Task Resolve_returns_a_track_carrying_the_absolute_linked_path()
    {
        var trackId = SeedImportedRow("/Users/me/Music/karma.flac", "Karma Police", "Radiohead");

        var track = await CreateSource().ResolveAsync(trackId);

        Assert.NotNull(track);
        Assert.Equal("/Users/me/Music/karma.flac", track!.FilePath);
        Assert.Equal("Karma Police", track.Name);
        Assert.Equal(trackId, track.Id.ToString());
        Assert.Equal(ImportedTrackSource.Source, track.SourceId);
        Assert.Equal("Radiohead", ((IDescribedTrack)track).ArtistName);
    }

    [Fact]
    public async Task Resolve_returns_null_for_an_unknown_id()
        => Assert.Null(await CreateSource().ResolveAsync(TrackId.Generate().ToString()));

    [Fact]
    public async Task ResolveMany_returns_only_the_ids_it_owns()
    {
        var present = SeedImportedRow("/a.flac");
        var unknown = TrackId.Generate().ToString();

        var resolved = await CreateSource().ResolveManyAsync([present, unknown]);

        var track = Assert.Single(resolved);
        Assert.Equal(present, track.Id.ToString());
    }
}