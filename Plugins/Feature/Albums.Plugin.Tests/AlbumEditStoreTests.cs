// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Albums;
using Albums.Plugin.Data.Repository;
using Albums.Plugin.Data;
using Albums.Plugin.Events;
using Albums.Plugin.MediaScan;
using Albums.Plugin.Metadata;
using Aurena.Infrastructure.Data;
using Aurena.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using AlbumContext = Albums.Plugin.Data.Repository.AlbumContext;
using AlbumRepository = Albums.Plugin.Data.Repository.AlbumRepository;
using AlbumEntity = Albums.Plugin.Data.Models.Album;

namespace Albums.Plugin.Tests;

// AlbumEditStore persists a whole album edit in one transaction under optimistic concurrency. These run
// against an in-memory AlbumContext; the sidecar service is substituted.
public sealed class AlbumEditStoreTests : IDisposable
{
    private readonly SyncBus _bus = new();
    private readonly SqliteConnection _connection;
    private readonly ServiceProvider _provider;
    private readonly ISidecarService _sidecar = Substitute.For<ISidecarService>();

    public AlbumEditStoreTests()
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
    }

    public void Dispose()
    {
        _provider.Dispose();
        _connection.Dispose();
    }

    private AlbumEditStore CreateService()
        => new(_sidecar, _provider.GetRequiredService<IServiceScopeFactory>(), _bus,
            NullLogger<AlbumEditStore>.Instance);

    // ── SaveAlbumEdit: album fields (DB) ─────────────────────────────────────────

    [Fact]
    public async Task SaveAlbumEdit_PersistsFields_AggregatesGenres_AndPublishes()
    {
        // Arrange
        var album = new AlbumEntity("Old Name", "Old Artist", 1990);
        using (var scope = _provider.CreateScope())
        {
            var sp = scope.ServiceProvider;
            await sp.GetRequiredService<IAlbumWriter>().AddOrUpdateAsync(album);
            await sp.GetRequiredService<IUnitOfWork<AlbumContext>>().SaveChangesAsync();
        }

        _sidecar.AggregateGenresAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(["Rock", "Indie"]);

        // Act — an album-fields-only edit (no track updates), carrying the loaded version as the editor does.
        await CreateService().SaveAlbumEditAsync(
            album.Id, "New Name", "New Artist", 2005, ["/a.flac", "/b.flac"], [],
            expectedVersion: album.Version);

        // Assert
        using var verify = _provider.CreateScope();
        var loaded = await verify.ServiceProvider.GetRequiredService<IAlbumWriter>().GetTrackedAlbumByIdAsync(album.Id);
        Assert.Equal("New Name", loaded!.Name);
        Assert.Equal("New Artist", loaded.Artist);
        Assert.Equal(2005u, loaded.Year);
        Assert.Equal(["Rock", "Indie"], loaded.Genres);
        Assert.Single(_bus.Published.OfType<AlbumUpdatedEvent>());
    }

    [Fact]
    public async Task SaveAlbumEdit_TrackOnlyEditFromAStaleVersion_IsAConflict()
    {
        // Arrange — the album was changed elsewhere after the editor loaded it.
        var album = new AlbumEntity("Album", "Artist", 2000);
        var track = new Data.Models.AlbumTrack("Artist/Album/01.flac") { Name = "One", Index = 1 };
        album.Tracks.Add(track);
        using (var scope = _provider.CreateScope())
        {
            var sp = scope.ServiceProvider;
            await sp.GetRequiredService<IAlbumWriter>().AddOrUpdateAsync(album);
            await sp.GetRequiredService<IUnitOfWork<AlbumContext>>().SaveChangesAsync();
        }

        _sidecar.AggregateGenresAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns([]);
        var staleVersion = Guid.NewGuid();

        // Act — the album fields are unchanged; only a track's title is edited.
        var outcome = await CreateService().SaveAlbumEditAsync(
            album.Id, "Album", "Artist", 2000, [], [new TrackDetailUpdate(track.Id, "Renamed", 1, 1, null)],
            expectedVersion: staleVersion);

        // Assert
        Assert.Equal(AlbumUpdateOutcome.Conflict, outcome);
    }

    [Fact]
    public async Task SaveAlbumEdit_TrackOnlyEdit_MovesTheAlbumVersionOn()
    {
        // Arrange
        var album = new AlbumEntity("Album", "Artist", 2000);
        var track = new Data.Models.AlbumTrack("Artist/Album/01.flac") { Name = "One", Index = 1 };
        album.Tracks.Add(track);
        using (var scope = _provider.CreateScope())
        {
            var sp = scope.ServiceProvider;
            await sp.GetRequiredService<IAlbumWriter>().AddOrUpdateAsync(album);
            await sp.GetRequiredService<IUnitOfWork<AlbumContext>>().SaveChangesAsync();
        }

        _sidecar.AggregateGenresAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns([]);
        var loadedVersion = album.Version;

        // Act — the album fields are unchanged; only a track's title is edited.
        await CreateService().SaveAlbumEditAsync(
            album.Id, "Album", "Artist", 2000, [], [new TrackDetailUpdate(track.Id, "Renamed", 1, 1, null)],
            expectedVersion: loadedVersion);

        // Assert — a writer still holding the loaded version must now be refused.
        using var verify = _provider.CreateScope();
        var current = await verify.ServiceProvider.GetRequiredService<IAlbumReader>().GetAlbumVersionAsync(album.Id);
        Assert.NotEqual(loadedVersion, current);
    }

    [Fact]
    public async Task SaveAlbumEdit_UnknownAlbum_IsNoOp()
    {
        // Arrange
        _sidecar.AggregateGenresAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns([]);

        // Act — an album id that was never persisted must not throw or publish.
        var unknownId = new AlbumEntity("ghost", "ghost", 2000).Id;
        var outcome = await CreateService().SaveAlbumEditAsync(unknownId, "X", "Y", 2000, [], []);

        // Assert
        Assert.Equal(AlbumUpdateOutcome.NotFound, outcome);
        Assert.Empty(_bus.Published.OfType<AlbumUpdatedEvent>());
    }

    [Fact]
    public async Task SaveAlbumEdit_DatabaseRejectsTheWrite_ReportsFailed_NotNotFound()
    {
        // Arrange — the album exists, but the database refuses to update it.
        var album = new AlbumEntity("Old Name", "Old Artist", 1990);
        using (var scope = _provider.CreateScope())
        {
            var sp = scope.ServiceProvider;
            await sp.GetRequiredService<IAlbumWriter>().AddOrUpdateAsync(album);
            await sp.GetRequiredService<IUnitOfWork<AlbumContext>>().SaveChangesAsync();
        }

        RejectEveryAlbumUpdate();
        _sidecar.AggregateGenresAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns([]);

        // Act
        var outcome = await CreateService().SaveAlbumEditAsync(
            album.Id, "New Name", "New Artist", 2005, [], [], expectedVersion: album.Version);

        // Assert — a failed save is not a deleted album, and nothing is announced.
        Assert.Equal(AlbumUpdateOutcome.Failed, outcome);
        Assert.Empty(_bus.Published.OfType<AlbumUpdatedEvent>());
    }

    private void RejectEveryAlbumUpdate()
    {
        using var scope = _provider.CreateScope();
        var table = scope.ServiceProvider.GetRequiredService<AlbumContext>().Model
            .FindEntityType(typeof(AlbumEntity))!.GetTableName();
        using var command = _connection.CreateCommand();
        command.CommandText =
            $"CREATE TRIGGER reject_update BEFORE UPDATE ON \"{table}\" BEGIN SELECT RAISE(ABORT, 'rejected'); END;";
        command.ExecuteNonQuery();
    }
}