using Aurena.Core.Models;
using Aurena.Core.SmartPlaylists;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure;
using Aurena.Infrastructure.SmartPlaylists;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Tests.SmartPlaylists;

// Shared in-memory SQLite harness for the smart-playlist tests. EnsureCreated builds the schema from
// OnModelCreating (the options ctor skips the compiled model), so the new facet tables are present.
public abstract class SmartPlaylistEngineTestBase : IDisposable
{
    protected const string Source = "album";

    private readonly SqliteConnection _connection;
    protected readonly ServiceProvider Provider;

    protected SmartPlaylistEngineTestBase()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();

        var services = new ServiceCollection();
        services.AddDbContext<AurenaContext>(o => o.UseSqlite(_connection));
        Provider = services.BuildServiceProvider();

        using var scope = Provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<AurenaContext>().Database.EnsureCreated();
    }

    public void Dispose()
    {
        Provider.Dispose();
        _connection.Dispose();
    }

    protected ISmartPlaylistEngine NewEngine()
    {
        var catalog = new TrackPropertyCatalog();
        return new SmartPlaylistEngine(
            Provider.GetRequiredService<IServiceScopeFactory>(),
            new SmartPlaylistValidator(catalog),
            new QueryTranslator(catalog));
    }

    // Seeds one track's facet row plus optional genres / rating / play history, in their own tables.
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
        using var ctx = new AurenaContext(
            new DbContextOptionsBuilder<AurenaContext>().UseSqlite(_connection).Options);

        ctx.TrackIndex.Add(new TrackIndexEntity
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
            ctx.TrackGenres.Add(new TrackGenreEntity { SourceId = Source, TrackId = trackId, Genre = genre });
        }

        if (rating > 0)
        {
            ctx.TrackRatings.Add(new TrackRating
            {
                SourceId = Source, TrackId = trackId, Rating = rating, UpdatedUtc = DateTime.UtcNow
            });
        }

        if (playCount > 0 || lastPlayed is not null)
        {
            ctx.TrackPlayHistory.Add(new TrackPlayHistoryEntity
            {
                SourceId = Source,
                TrackId = trackId,
                PlayCount = playCount,
                LastPlayedUtc = lastPlayed ?? DateTime.UtcNow
            });
        }

        ctx.SaveChanges();
        return trackId;
    }

    protected static SmartPlaylistDefinition Where(params QueryNode[] rules)
    {
        return new SmartPlaylistDefinition(new RuleGroup(LogicalOperator.And, rules), [], null);
    }

    protected static Rule Rule(TrackProperty property, FilterOperator op, QueryValue value)
    {
        return new Rule(property, op, value);
    }
}