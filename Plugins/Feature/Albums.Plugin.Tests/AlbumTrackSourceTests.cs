// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Repository;
using Albums.Plugin.Data;
using Albums.Plugin.Tracks;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using AlbumContext = Albums.Plugin.Data.Repository.AlbumContext;
using AlbumRepository = Albums.Plugin.Data.Repository.AlbumRepository;
using AlbumEntity = Albums.Plugin.Data.Models.Album;
using TrackEntity = Albums.Plugin.Data.Models.AlbumTrack;

namespace Albums.Plugin.Tests;

public sealed class AlbumTrackSourceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly IMediaPoolService _mediaPool = Substitute.For<IMediaPoolService>();
    private readonly ServiceProvider _provider;

    public AlbumTrackSourceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();

        var services = new ServiceCollection();
        services.AddDbContext<AlbumContext>(o => o.UseSqlite(_connection));
        services.AddAlbumRepository();
        services.AddUnitOfWork<AlbumContext>();
        _provider = services.BuildServiceProvider();

        using var scope = _provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<AlbumContext>().Database.EnsureCreated();

        _mediaPool.ResolvePath(Arg.Any<TrackEntity>()).Returns(ci => ((TrackEntity)ci[0]).FilePath);
    }

    public void Dispose()
    {
        _provider.Dispose();
        _connection.Dispose();
    }

    private AlbumTrackSource NewSource()
        => new(_provider.GetRequiredService<IServiceScopeFactory>(), _mediaPool);

    private async Task<TrackEntity> SeedTrackAsync()
    {
        var album = new AlbumEntity("Paranoid", "Black Sabbath", 1970);
        var track = new TrackEntity("Black Sabbath/Paranoid/01.flac")
        {
            AlbumId = album.Id,
            Name = "War Pigs",
            Index = 1,
            DiscNumber = 1
        };
        album.Tracks.Add(track);

        using var scope = _provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IAlbumWriter>().AddOrUpdateAsync(album);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork<AlbumContext>>().SaveChangesAsync();
        return track;
    }

    private async Task<IReadOnlyList<TrackEntity>> SeedAlbumAsync(params string[] trackNames)
    {
        var album = new AlbumEntity("Paranoid", "Black Sabbath", 1970);
        var tracks = new List<TrackEntity>();
        for (var i = 0; i < trackNames.Length; i++)
        {
            var track = new TrackEntity($"Black Sabbath/Paranoid/{i + 1:00}.flac")
            {
                AlbumId = album.Id,
                Name = trackNames[i],
                Index = i + 1,
                DiscNumber = 1
            };
            album.Tracks.Add(track);
            tracks.Add(track);
        }

        using var scope = _provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IAlbumWriter>().AddOrUpdateAsync(album);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork<AlbumContext>>().SaveChangesAsync();
        return tracks;
    }

    [Fact]
    public async Task ResolveAsync_populates_album_and_artist_for_display()
    {
        var track = await SeedTrackAsync();

        var resolved = await NewSource().ResolveAsync(track.Id.ToString());

        var described = Assert.IsAssignableFrom<IDescribedTrack>(resolved);
        Assert.Equal("War Pigs", described.Name);
        Assert.Equal("Paranoid", described.AlbumName);
        Assert.Equal("Black Sabbath", described.ArtistName);
    }

    [Fact]
    public async Task ResolveAsync_gives_the_track_the_absolute_path_of_its_file()
    {
        var track = await SeedTrackAsync();
        _mediaPool.ResolvePath(Arg.Any<TrackEntity>()).Returns(ci => "/pool/" + ((TrackEntity)ci[0]).FilePath);

        var resolved = await NewSource().ResolveAsync(track.Id.ToString());

        Assert.Equal("/pool/Black Sabbath/Paranoid/01.flac", Assert.IsAssignableFrom<IFileTrack>(resolved).FilePath);
    }

    [Fact]
    public async Task ResolveAsync_unknown_id_returns_null()
        => Assert.Null(await NewSource().ResolveAsync(TrackId.Generate().ToString()));

    [Fact]
    public async Task ResolveManyAsync_resolves_a_batch_with_display_fields()
    {
        var tracks = await SeedAlbumAsync("War Pigs", "Paranoid", "Iron Man");
        var ids = tracks.Select(t => t.Id.ToString()).ToList();

        var resolved = await NewSource().ResolveManyAsync(ids);

        Assert.Equal(3, resolved.Count);
        Assert.Equal(
            ["Iron Man", "Paranoid", "War Pigs"],
            resolved.Select(t => t.Name).OrderBy(n => n));
        var described = Assert.IsAssignableFrom<IDescribedTrack>(resolved[0]);
        Assert.Equal("Paranoid", described.AlbumName);
        Assert.Equal("Black Sabbath", described.ArtistName);
    }

    [Fact]
    public async Task FilterExistingAsync_returns_only_the_ids_the_source_still_holds()
    {
        // The orphan-metadata sweep relies on this: a mix of a live id and a gone id must come back with
        // only the live one, so the sweep deletes exactly the metadata whose track no longer exists.
        var tracks = await SeedAlbumAsync("War Pigs", "Iron Man");
        var live = tracks[0].Id.ToString();
        var gone = TrackId.Generate().ToString();

        var existing = await NewSource().FilterExistingAsync([live, gone]);

        Assert.Contains(live, existing);
        Assert.DoesNotContain(gone, existing);
    }

    [Fact]
    public async Task ResolveManyAsync_omits_unresolvable_ids()
    {
        var tracks = await SeedAlbumAsync("War Pigs", "Paranoid");
        var ids = new List<string>
        {
            tracks[0].Id.ToString(),
            TrackId.Generate().ToString(), // valid id, no such track
            "not-a-track-id", // unparseable
            tracks[1].Id.ToString()
        };

        var resolved = await NewSource().ResolveManyAsync(ids);

        Assert.Equal(2, resolved.Count);
        Assert.Equal(
            new[]
            {
                tracks[0].Id,
                tracks[1].Id
            }.OrderBy(id => id.ToString()),
            resolved.Select(t => t.Id).OrderBy(id => id.ToString()));
    }

    [Fact]
    public async Task ResolveManyAsync_empty_input_returns_empty()
        => Assert.Empty(await NewSource().ResolveManyAsync([]));
}