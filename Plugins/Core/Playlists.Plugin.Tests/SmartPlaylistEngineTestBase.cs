using Aurena.Core.TrackIndex;
using Aurena.Core.TypedIds;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Playlists.Plugin.Data.Models;
using Playlists.Plugin.Data.Repository;
using Playlists.Plugin.SmartPlaylists;

namespace Playlists.Plugin.Tests;

// Shared in-memory SQLite harness for the smart-playlist engine tests. EnsureCreated builds the schema
// from OnModelCreating (the options ctor skips the compiled model), so the facet tables are present.
// Rating is a column on the index row now, so the harness seeds it directly rather than via a rating
// table — the engine reads it off the index, no cross-context join.
public abstract class SmartPlaylistEngineTestBase : IDisposable
{
    protected static readonly SourceId Source = Aurena.Testing.SharedTestData.Source;

    private readonly SqliteConnection _connection;
    protected readonly ServiceProvider Provider;

    protected SmartPlaylistEngineTestBase()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();

        var services = new ServiceCollection();
        services.AddDbContext<PlaylistContext>(o => o.UseSqlite(_connection));
        Provider = services.BuildServiceProvider();

        using var scope = Provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<PlaylistContext>().Database.EnsureCreated();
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
            Provider.GetRequiredService<IServiceScopeFactory>(),
            new SmartPlaylistValidator(catalog),
            new QueryTranslator(catalog));
    }

    // Seeds one track's facet row (Rating included) plus optional genres / play history in their own
    // tables.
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
        using var ctx = new PlaylistContext(
            new DbContextOptionsBuilder<PlaylistContext>().UseSqlite(_connection).Options);

        ctx.TrackIndex.Add(new TrackIndexEntity
        {
            SourceId = Source,
            TrackId = trackId,
            Name = name,
            AlbumName = album,
            ArtistName = artist,
            DurationTicks = (duration ?? TimeSpan.FromMinutes(3)).Ticks,
            DateAddedUtc = dateAdded ?? DateTime.UtcNow,
            TrackType = trackType,
            Rating = rating
        });

        foreach (var genre in genres ?? [])
        {
            ctx.TrackGenres.Add(new TrackGenreEntity
            {
                SourceId = Source,
                TrackId = trackId,
                Genre = genre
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

    private protected static SmartPlaylistDefinition Where(params QueryNode[] rules)
        => new(new RuleGroup(LogicalOperator.And, rules), [
        ], null);

    private protected static Rule Rule(TrackProperty property, FilterOperator op, QueryValue value)
        => new(property, op, value);
}