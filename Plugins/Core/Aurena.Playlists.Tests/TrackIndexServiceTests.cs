using Aurena.Core;
using Aurena.Core.SmartPlaylists;
using Aurena.Core.TypedIds;
using Aurena.Playlists.Data.Models;
using Aurena.Playlists.Data.Repository;
using Aurena.Playlists.SmartPlaylists;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Aurena.Playlists.Tests;

public sealed class TrackIndexServiceTests : IDisposable
{
    private const string Source = "album";

    private readonly SqliteConnection _connection;
    private readonly ServiceProvider _provider;
    private readonly IRatingService _ratingService = Substitute.For<IRatingService>();

    public TrackIndexServiceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();

        var services = new ServiceCollection();
        services.AddDbContext<PlaylistContext>(o => o.UseSqlite(_connection));
        _provider = services.BuildServiceProvider();

        using var scope = _provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<PlaylistContext>().Database.EnsureCreated();
    }

    public void Dispose()
    {
        _provider.Dispose();
        _connection.Dispose();
    }

    private ITrackIndex NewIndex()
    {
        return new TrackIndexService(_provider.GetRequiredService<IServiceScopeFactory>(), _ratingService);
    }

    private PlaylistContext NewContext()
    {
        return new PlaylistContext(new DbContextOptionsBuilder<PlaylistContext>().UseSqlite(_connection).Options);
    }

    private static TrackFacets Facet(TrackId id, string name, params string[] genres)
    {
        return new TrackFacets(Source, id, name, "Album", "Artist", ArtistId.Generate(), genres,
            TimeSpan.FromMinutes(3),
            DateTime.UtcNow, TrackType.Music);
    }

    [Fact]
    public async Task Upsert_inserts_index_and_genre_rows()
    {
        var id = TrackId.Generate();

        await NewIndex().UpsertAsync([Facet(id, "One", "Rock", "Metal")]);

        await using var ctx = NewContext();
        Assert.Equal("One", (await ctx.TrackIndex.SingleAsync(x => x.TrackId == id)).Name);
        Assert.Equal(2, await ctx.TrackGenres.CountAsync(g => g.TrackId == id));
    }

    [Fact]
    public async Task Upsert_updates_existing_and_rebuilds_genres()
    {
        var id = TrackId.Generate();
        var index = NewIndex();
        await index.UpsertAsync([Facet(id, "Old", "Rock", "Metal")]);

        await index.UpsertAsync([Facet(id, "New", "Jazz")]);

        await using var ctx = NewContext();
        Assert.Equal("New", (await ctx.TrackIndex.SingleAsync(x => x.TrackId == id)).Name);
        var genres = await ctx.TrackGenres.Where(g => g.TrackId == id).Select(g => g.Genre).ToListAsync();
        Assert.Equal(["Jazz"], genres);
    }

    [Fact]
    public async Task Remove_deletes_index_and_genre_rows()
    {
        var id = TrackId.Generate();
        var index = NewIndex();
        await index.UpsertAsync([Facet(id, "One", "Rock")]);

        await index.RemoveAsync(Source, [id]);

        await using var ctx = NewContext();
        Assert.False(await ctx.TrackIndex.AnyAsync(x => x.TrackId == id));
        Assert.False(await ctx.TrackGenres.AnyAsync(g => g.TrackId == id));
    }

    [Fact]
    public async Task Upsert_deduplicates_genres_case_insensitively()
    {
        var id = TrackId.Generate();

        await NewIndex().UpsertAsync([Facet(id, "One", "Rock", "rock", " Rock ")]);

        await using var ctx = NewContext();
        Assert.Equal(1, await ctx.TrackGenres.CountAsync(g => g.TrackId == id));
    }

    [Fact]
    public async Task Upsert_seeds_rating_facet_from_the_rating_store()
    {
        // A rating set before the track was indexed (RatingFacetSync's UPDATE matched no row) must land
        // on the index row when it is created, read straight from the kernel rating store.
        var id = TrackId.Generate();
        _ratingService.GetRating(Source, id).Returns(4);

        await NewIndex().UpsertAsync([Facet(id, "Rated")]);

        await using var ctx = NewContext();
        Assert.Equal(4, (await ctx.TrackIndex.SingleAsync(x => x.TrackId == id)).Rating);
    }
}
