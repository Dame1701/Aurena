// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Repository;
using Albums.Plugin.Data;
using Albums.Plugin.Integrations.Library;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.MediaLibrary;
using Aurena.Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using AlbumContext = Albums.Plugin.Data.Repository.AlbumContext;
using AlbumRepository = Albums.Plugin.Data.Repository.AlbumRepository;
using AlbumEntity = Albums.Plugin.Data.Models.Album;

namespace Albums.Plugin.Tests;

// Stock SQLite folds only ASCII in lower(), so a name starting with a capital like "É" never matched a lower-cased
// search. These tests open the database through the same connection interceptor the app uses, on a file database
// (the interceptor fires when EF itself opens the connection, which an in-memory one held open by the test never does).
public sealed class AlbumLibrarySourceUnicodeTests : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "aurena-unicode-" + Guid.NewGuid().ToString("N"));

    private readonly ServiceProvider _provider;

    public AlbumLibrarySourceUnicodeTests()
    {
        Directory.CreateDirectory(_directory);
        var services = new ServiceCollection();
        services.AddDbContext<AlbumContext>(o => o
            .UseSqlite($"Data Source={Path.Combine(_directory, "albums.db")}")
            .AddInterceptors(AurenaSqliteConnectionInterceptor.Instance));
        services.AddAlbumRepository();
        services.AddUnitOfWork<AlbumContext>();
        _provider = services.BuildServiceProvider();

        using var scope = _provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<AlbumContext>().Database.EnsureCreated();
    }

    public void Dispose()
    {
        _provider.Dispose();
        SqliteConnection.ClearAllPools();
        Directory.Delete(_directory, true);
    }

    private AlbumLibrarySource CreateService()
        => new(_provider.GetRequiredService<IServiceScopeFactory>(), Substitute.For<IMediaPoolService>());

    private async Task SeedAsync(string name, string artist)
    {
        using var scope = _provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IAlbumWriter>()
            .AddOrUpdateAsync(new AlbumEntity(name, artist, 2000));
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork<AlbumContext>>().SaveChangesAsync();
    }

    [Fact]
    public async Task SearchAlbums_NameStartingWithAccentedCapital_MatchesALowerCaseQuery()
    {
        // Arrange
        await SeedAsync("Édith Piaf Sings", "Piaf");
        await SeedAsync("Plain Album", "Someone");

        // Act
        var results = await CreateService().SearchAlbumsAsync("édith", 50, 0);

        // Assert
        Assert.Equal("Édith Piaf Sings", Assert.Single(results).Name);
    }

    [Fact]
    public async Task SearchArtists_NameStartingWithAccentedCapital_MatchesALowerCaseQuery()
    {
        // Arrange
        await SeedAsync("Plain Album", "Ørjan Band");
        await SeedAsync("Other Album", "Someone");

        // Act
        var results = await CreateService().SearchArtistsAsync("ørjan", 50, 0);

        // Assert
        Assert.Equal("Ørjan Band", Assert.Single(results).Name);
    }
}
