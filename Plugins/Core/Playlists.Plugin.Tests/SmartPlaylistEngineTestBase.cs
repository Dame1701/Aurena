// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Aurena.Core.TrackIndex;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Aurena.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Playlists.Plugin.SmartPlaylists;

namespace Playlists.Plugin.Tests;

// Shared in-memory SQLite harness for the smart-playlist engine tests. The facet read model lives in the
// kernel now, so the engine reads it through ITrackFacetReader — the tests substitute that seam with a
// reader over a test-local context that maps the same public Core read-models (TrackFacetRow /
// TrackGenreRow / TrackPlayHistoryRow) plus TrackRating. Rating is its own row now (a cross-context join in
// production, one context here), so the harness seeds it as a TrackRating rather than a column on the facet.
public abstract class SmartPlaylistEngineTestBase : IDisposable
{
    protected static readonly SourceId Source = SharedTestData.Source;

    private readonly SqliteConnection _connection;
    protected readonly ServiceProvider Provider;

    protected SmartPlaylistEngineTestBase()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();

        var services = new ServiceCollection();
        services.AddDbContext<FacetTestContext>(o => o.UseSqlite(_connection));
        Provider = services.BuildServiceProvider();

        using var scope = Provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<FacetTestContext>().Database.EnsureCreated();
    }

    public void Dispose()
    {
        Provider.Dispose();
        _connection.Dispose();
    }

    private protected ISmartPlaylistEngine NewEngine()
    {
        var catalog = new TrackPropertyCatalog();
        return new SmartPlaylistEngine(
            new TestTrackFacetReader(Provider.GetRequiredService<IServiceScopeFactory>()),
            new SmartPlaylistValidator(catalog),
            new QueryTranslator(catalog));
    }

    // Seeds one track's facet row plus optional genres, play history and rating in their own tables — the
    // same shape ITrackFacetReader exposes in production.
    protected TrackId SeedTrack(
        string name,
        string album = "Album",
        string artist = "Artist",
        TimeSpan? duration = null,
        DateTime? dateAdded = null,
        IReadOnlyList<string>? genres = null,
        int rating = 0,
        int playCount = 0,
        DateTime? lastPlayed = null,
        TrackType trackType = TrackType.Music)
    {
        var trackId = TrackId.Generate();
        using var ctx = new FacetTestContext(
            new DbContextOptionsBuilder<FacetTestContext>().UseSqlite(_connection).Options);

        ctx.TrackFacets.Add(new TrackFacetRow
        {
            SourceId = Source,
            TrackId = trackId,
            Name = name,
            AlbumName = album,
            ArtistName = artist,
            DurationTicks = (duration ?? TimeSpan.FromMinutes(3)).Ticks,
            DateAddedUtc = dateAdded ?? DateTime.UtcNow,
            TrackType = trackType
        });

        foreach (var genre in genres ?? [])
        {
            ctx.TrackGenres.Add(new TrackGenreRow
            {
                SourceId = Source,
                TrackId = trackId,
                Genre = genre
            });
        }

        if (playCount > 0 || lastPlayed is not null)
        {
            ctx.TrackPlayHistory.Add(new TrackPlayHistoryRow
            {
                SourceId = Source,
                TrackId = trackId,
                PlayCount = playCount,
                LastPlayedUtc = lastPlayed ?? DateTime.UtcNow
            });
        }

        if (rating > 0)
        {
            ctx.TrackRatings.Add(new TrackRating
            {
                SourceId = Source,
                TrackId = trackId,
                Rating = rating,
                UpdatedUtc = DateTime.UtcNow
            });
        }

        ctx.SaveChanges();
        return trackId;
    }

    private protected static SmartPlaylistDefinition Where(params QueryNode[] rules)
        => new(new RuleGroup(LogicalOperator.And, rules), [
        ], null);

    private protected static Rule Rule(TrackProperty property, FilterOperator op, QueryValue value)
        => new(property, op, value);

    // A test double for the kernel read seam: hands the engine AsNoTracking IQueryables over the test
    // context, exactly as the real reader does over AurenaContext.
    private sealed class TestTrackFacetReader(IServiceScopeFactory scopeFactory) : ITrackFacetReader
    {
        public async Task<T> ReadAsync<T>(
            Func<ITrackFacetSources, CancellationToken, Task<T>> query, CancellationToken cancellationToken = default)
        {
            using var scope = scopeFactory.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<FacetTestContext>();
            return await query(new Sources(context), cancellationToken);
        }

        private sealed class Sources(FacetTestContext context) : ITrackFacetSources
        {
            public IQueryable<TrackFacetRow> Tracks => context.TrackFacets.AsNoTracking();
            public IQueryable<TrackGenreRow> Genres => context.TrackGenres.AsNoTracking();
            public IQueryable<TrackPlayHistoryRow> Plays => context.TrackPlayHistory.AsNoTracking();
            public IQueryable<TrackRating> Ratings => context.TrackRatings.AsNoTracking();
        }
    }

    // Maps the public Core facet read-models + TrackRating the same way AurenaContext does, so EnsureCreated
    // builds an equivalent schema for the engine's queries to run against.
    private sealed class FacetTestContext(DbContextOptions<FacetTestContext> options) : DbContext(options)
    {
        public DbSet<TrackFacetRow> TrackFacets => Set<TrackFacetRow>();
        public DbSet<TrackGenreRow> TrackGenres => Set<TrackGenreRow>();
        public DbSet<TrackPlayHistoryRow> TrackPlayHistory => Set<TrackPlayHistoryRow>();
        public DbSet<TrackRating> TrackRatings => Set<TrackRating>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<TrackFacetRow>().ToTable("Idx_TrackFacet")
                .HasKey(x => new
                {
                    x.SourceId,
                    x.TrackId
                });
            modelBuilder.Entity<TrackGenreRow>().ToTable("Idx_TrackGenre")
                .HasKey(x => new
                {
                    x.SourceId,
                    x.TrackId,
                    x.Genre
                });
            modelBuilder.Entity<TrackPlayHistoryRow>().ToTable("Idx_TrackPlayHistory")
                .HasKey(x => new
                {
                    x.SourceId,
                    x.TrackId
                });
            modelBuilder.Entity<TrackRating>().ToTable("Aud_TrackRating")
                .HasKey(x => new
                {
                    x.SourceId,
                    x.TrackId
                });
        }

        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
        {
            configurationBuilder.Properties<SourceId>().HaveConversion<SourceIdValueConverter>();
            configurationBuilder.Properties<TrackId>().HaveConversion<TrackIdValueConverter>();
            configurationBuilder.Properties<ArtistId>().HaveConversion<ArtistIdValueConverter>();
            configurationBuilder.ApplyUtcDateTimeConventions();
        }
    }
}