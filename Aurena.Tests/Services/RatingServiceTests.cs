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

public sealed class RatingServiceTests : IDisposable
{
    private static readonly SourceId Source = SharedTestData.Source;
    private readonly SyncBus _bus = new();

    private readonly SqliteConnection _connection;
    private readonly ServiceProvider _provider;

    public RatingServiceTests()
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

    private RatingService NewService()
        => new(
            _provider.GetRequiredService<IServiceScopeFactory>(), _bus, NullLogger<RatingService>.Instance);

    [Fact]
    public async Task SetRatingAsync_persists_and_is_readable()
    {
        // Arrange
        var service = NewService();
        var trackId = TrackId.Generate();

        // Act
        await service.SetRatingAsync(Source, trackId, 4);

        // Assert
        Assert.Equal(4, service.GetRating(Source, trackId));
        Assert.Equal(4, await StoredRatingAsync(trackId));
    }

    [Fact]
    public async Task SetRatingAsync_clamps_out_of_range_values()
    {
        // Arrange
        var service = NewService();
        var trackId = TrackId.Generate();

        // Act
        await service.SetRatingAsync(Source, trackId, 9);

        // Assert
        Assert.Equal(5, service.GetRating(Source, trackId));
    }

    [Fact]
    public async Task SetRatingAsync_zero_deletes_the_row()
    {
        // Arrange
        var service = NewService();
        var trackId = TrackId.Generate();
        await service.SetRatingAsync(Source, trackId, 3);

        // Act
        await service.SetRatingAsync(Source, trackId, 0);

        // Assert
        Assert.Equal(0, service.GetRating(Source, trackId));
        Assert.Null(await StoredRatingAsync(trackId));
    }

    [Fact]
    public async Task SetRatingAsync_updates_an_existing_rating()
    {
        // Arrange
        var service = NewService();
        var trackId = TrackId.Generate();
        await service.SetRatingAsync(Source, trackId, 2);

        // Act
        await service.SetRatingAsync(Source, trackId, 5);

        // Assert
        Assert.Equal(5, service.GetRating(Source, trackId));
        Assert.Equal(5, await StoredRatingAsync(trackId));
    }

    [Fact]
    public async Task SetRatingAsync_publishes_a_change_event()
    {
        // Arrange
        var service = NewService();
        var trackId = TrackId.Generate();

        // Act
        await service.SetRatingAsync(Source, trackId, 3);

        // Assert
        var published = Assert.IsType<TrackRatingChangedEvent>(Assert.Single(_bus.Published));
        Assert.Equal(Source, published.SourceId);
        Assert.Equal(trackId, published.TrackId);
        Assert.Equal(3, published.Rating);
    }

    [Fact]
    public async Task LoadAsync_hydrates_the_cache_from_storage()
    {
        // Arrange
        var trackId = TrackId.Generate();
        await NewService().SetRatingAsync(Source, trackId, 4);
        var fresh = NewService();

        // Act
        await fresh.LoadAsync();

        // Assert
        Assert.Equal(4, fresh.GetRating(Source, trackId));
    }

    [Fact]
    public async Task GetRating_returns_zero_for_an_unrated_track()
    {
        // Arrange — prime the (empty) cache as RatingServiceInitializer would, so the synchronous
        // GetRating below takes the lock-free fast path rather than the assert-guarded blocking load.
        var service = NewService();
        await service.LoadAsync();

        // Act
        var rating = service.GetRating(Source, TrackId.Generate());

        // Assert
        Assert.Equal(0, rating);
    }

    private async Task<int?> StoredRatingAsync(TrackId trackId)
    {
        await using var ctx = new AurenaContext(
            new DbContextOptionsBuilder<AurenaContext>().UseSqlite(_connection).Options);
        var row = await ctx.TrackRatings.AsNoTracking()
            .FirstOrDefaultAsync(r => r.SourceId == Source && r.TrackId == trackId);
        return row?.Rating;
    }
}