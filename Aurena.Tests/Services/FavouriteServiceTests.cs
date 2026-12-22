// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Aurena.Infrastructure.Data.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aurena.Tests.Services;

public sealed class FavouriteServiceTests : IDisposable
{
    private static readonly SourceId Source = SharedTestData.Source;
    private readonly SyncBus _bus = new();

    private readonly SqliteConnection _connection;
    private readonly ServiceProvider _provider;

    public FavouriteServiceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();

        var services = new ServiceCollection();
        services.AddDbContext<AurenaContext>(o => o.UseSqlite(_connection));
        _provider = services.BuildServiceProvider();

        using var scope = _provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<AurenaContext>().Database.EnsureCreated();
    }

    public void Dispose()
    {
        _provider.Dispose();
        _connection.Dispose();
    }

    private FavouriteService NewService()
        => new(
            _provider.GetRequiredService<IServiceScopeFactory>(), _bus, NullLogger<FavouriteService>.Instance);

    [Fact]
    public async Task SetFavouriteAsync_persists_and_is_readable()
    {
        // Arrange
        var service = NewService();
        var trackId = TrackId.Generate();

        // Act
        await service.SetFavouriteAsync(Source, trackId, true);

        // Assert
        Assert.True(service.IsFavourite(Source, trackId));
        Assert.True(await StoredFavouriteAsync(trackId));
    }

    [Fact]
    public async Task SetFavouriteAsync_false_deletes_the_row()
    {
        // Arrange
        var service = NewService();
        var trackId = TrackId.Generate();
        await service.SetFavouriteAsync(Source, trackId, true);

        // Act
        await service.SetFavouriteAsync(Source, trackId, false);

        // Assert
        Assert.False(service.IsFavourite(Source, trackId));
        Assert.False(await StoredFavouriteAsync(trackId));
    }

    [Fact]
    public async Task SetFavouriteAsync_twice_keeps_the_original_added_time()
    {
        // Arrange
        var service = NewService();
        var trackId = TrackId.Generate();
        await service.SetFavouriteAsync(Source, trackId, true);
        var firstAdded = service.GetFavourites().Single().AddedUtc;

        // Act — re-favouriting an already-favourited track is a no-op, not a re-stamp.
        await service.SetFavouriteAsync(Source, trackId, true);

        // Assert
        Assert.Equal(firstAdded, service.GetFavourites().Single().AddedUtc);
    }

    [Fact]
    public async Task GetFavourites_returns_every_favourite()
    {
        // Arrange
        var service = NewService();
        var first = TrackId.Generate();
        var second = TrackId.Generate();
        await service.SetFavouriteAsync(Source, first, true);
        await service.SetFavouriteAsync(Source, second, true);

        // Act
        var favourites = service.GetFavourites();

        // Assert
        Assert.Equal(
            new[]
            {
                first,
                second
            }.OrderBy(id => id.ToString()),
            favourites.Select(f => f.TrackId).OrderBy(id => id.ToString()));
        Assert.All(favourites, f => Assert.Equal(Source, f.SourceId));
    }

    [Fact]
    public async Task SetFavouriteAsync_publishes_a_change_event()
    {
        // Arrange
        var service = NewService();
        var trackId = TrackId.Generate();

        // Act
        await service.SetFavouriteAsync(Source, trackId, true);

        // Assert
        var published = Assert.IsType<TrackFavouriteChangedEvent>(Assert.Single(_bus.Published));
        Assert.Equal(Source, published.SourceId);
        Assert.Equal(trackId, published.TrackId);
        Assert.True(published.IsFavourite);
    }

    [Fact]
    public async Task LoadAsync_hydrates_the_cache_from_storage()
    {
        // Arrange
        var trackId = TrackId.Generate();
        await NewService().SetFavouriteAsync(Source, trackId, true);
        var fresh = NewService();

        // Act
        await fresh.LoadAsync();

        // Assert
        Assert.True(fresh.IsFavourite(Source, trackId));
    }

    [Fact]
    public async Task IsFavourite_returns_false_for_an_unfavourited_track()
    {
        // Arrange — prime the (empty) cache as FavouriteServiceInitializer would, so the synchronous
        // IsFavourite below takes the lock-free fast path rather than the assert-guarded blocking load.
        var service = NewService();
        await service.LoadAsync();

        // Act / Assert
        Assert.False(service.IsFavourite(Source, TrackId.Generate()));
    }

    private async Task<bool> StoredFavouriteAsync(TrackId trackId)
    {
        await using var ctx = new AurenaContext(
            new DbContextOptionsBuilder<AurenaContext>().UseSqlite(_connection).Options);
        return await ctx.TrackFavourites.AsNoTracking()
            .AnyAsync(f => f.SourceId == Source && f.TrackId == trackId);
    }
}