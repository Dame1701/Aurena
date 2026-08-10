// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Albums.Plugin.Events;
using Albums.Plugin.MediaScan;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Aurena.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using AlbumContext = Albums.Plugin.Data.Repository.AlbumContext;
using AlbumRepository = Albums.Plugin.Data.Repository.AlbumRepository;
using IAlbumRepository = Albums.Plugin.Data.Repository.IAlbumRepository;
using AlbumEntity = Albums.Plugin.Data.Models.Album;
using File = TagLib.File;
using TrackEntity = Albums.Plugin.Data.Models.AlbumTrack;

namespace Albums.Plugin.Tests;

// Characterization of the tag-save consumer: AlbumTagWriter.SaveTagsAsync re-hydrates the album by the
// SaveTrackTagsRequestedEvent.AlbumId the command now carries, writes the edited tags to the real files,
// re-reads them, persists the verified values to the DB and republishes AlbumUpdatedEvent. These pin that
// round-trip so the Collection -> AlbumId conversion of the command event preserved it.
public sealed class AlbumTagWriterTests : IDisposable
{
    private readonly SyncBus _bus = new();
    private readonly SqliteConnection _connection;
    private readonly ServiceProvider _provider;
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), "aurena-tagwriter-" + Guid.NewGuid());

    public AlbumTagWriterTests()
    {
        Directory.CreateDirectory(_tempRoot);
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();

        var services = new ServiceCollection();
        services.AddDbContext<AlbumContext>(o => o.UseSqlite(_connection));
        services.AddScoped<IAlbumRepository, AlbumRepository>();
        services.AddUnitOfWork<AlbumContext>();
        _provider = services.BuildServiceProvider();

        using var scope = _provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<AlbumContext>().Database.EnsureCreated();
    }

    public void Dispose()
    {
        _provider.Dispose();
        _connection.Dispose();
        if (Directory.Exists(_tempRoot))
        {
            Directory.Delete(_tempRoot, true);
        }
    }

    [Fact]
    public async Task SaveTags_WritesNewTagsToFiles_PersistsToDb_AndRepublishesUpdate()
    {
        // Arrange — a seeded album whose tracks store filename-only paths (as the DB does), backed by real
        // WAV files on disk carrying the OLD tags.
        var file1 = Path.Combine(_tempRoot, "01.wav");
        var file2 = Path.Combine(_tempRoot, "02.wav");
        WavFixture.Write(file1, "Old One", "Old Album", "Old Artist", 1, year: 1990);
        WavFixture.Write(file2, "Old Two", "Old Album", "Old Artist", 2, year: 1990);

        var album = new AlbumEntity("Old Album", "Old Artist", 1990);
        album.Tracks.Add(new TrackEntity("01.wav")
        {
            AlbumId = album.Id,
            Name = "Old One",
            Index = 1
        });
        album.Tracks.Add(new TrackEntity("02.wav")
        {
            AlbumId = album.Id,
            Name = "Old Two",
            Index = 2
        });
        await SeedAsync(album);

        var writer = new AlbumTagWriter(_bus, NullLogger<AlbumTagWriter>.Instance);
        var request = new SaveTrackTagsRequestedEvent(
            album.Id,
            "New Album",
            "New Artist",
            2001,
            [
                new TrackTagUpdate(file1, "New One", 1),
                new TrackTagUpdate(file2, "New Two", 2)
            ]);

        // Act
        using (var scope = _provider.CreateScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();
            var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork<AlbumContext>>();
            await writer.SaveTagsAsync(request, repo, uow);
        }

        // Assert — the DB reflects the new album-level details and per-track names, read back from the files.
        var saved = await GetAlbumAsync(album.Id);
        Assert.NotNull(saved);
        Assert.Equal("New Album", saved!.Name);
        Assert.Equal("New Artist", saved.Artist);
        Assert.Equal(2001u, saved.Year);
        Assert.Equal("New One", saved.Tracks.Single(t => t.FilePath == "01.wav").Name);
        Assert.Equal("New Two", saved.Tracks.Single(t => t.FilePath == "02.wav").Name);

        // And the files themselves now carry the new tags (the persisted values come from re-reading them).
        using var reread = File.Create(file1);
        Assert.Equal("New One", reread.Tag.Title);
        Assert.Equal("New Album", reread.Tag.Album);

        // The update is republished so the grid / index / open detail refresh.
        Assert.Contains(_bus.Published, e => e is AlbumUpdatedEvent u && u.Album.Id == album.Id);
    }

    [Fact]
    public async Task SaveTags_MissingFile_LeavesAlbumUntouched_AndPublishesNothing()
    {
        // Arrange — the referenced file does not exist, so nothing is verified and no write should happen.
        var album = new AlbumEntity("Untouched", "Artist", 2000);
        album.Tracks.Add(new TrackEntity("01.wav")
        {
            AlbumId = album.Id,
            Name = "One",
            Index = 1
        });
        await SeedAsync(album);

        var writer = new AlbumTagWriter(_bus, NullLogger<AlbumTagWriter>.Instance);
        var request = new SaveTrackTagsRequestedEvent(
            album.Id, "Renamed", "Renamed", 2001,
            [new TrackTagUpdate(Path.Combine(_tempRoot, "missing.wav"), "New", 1)]);

        // Act
        using (var scope = _provider.CreateScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();
            var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork<AlbumContext>>();
            await writer.SaveTagsAsync(request, repo, uow);
        }

        // Assert — the album keeps its original details and no update was announced.
        var saved = await GetAlbumAsync(album.Id);
        Assert.Equal("Untouched", saved!.Name);
        Assert.DoesNotContain(_bus.Published, e => e is AlbumUpdatedEvent);
    }

    private async Task SeedAsync(AlbumEntity album)
    {
        using var scope = _provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IAlbumRepository>().AddOrUpdateAsync(album);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork<AlbumContext>>().SaveChangesAsync();
    }

    private async Task<AlbumEntity?> GetAlbumAsync(AlbumId id)
    {
        using var scope = _provider.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IAlbumRepository>().GetAlbumByIdReadOnlyAsync(id);
    }
}