using Aurena.Core.SmartPlaylists;
using Aurena.Core.TypedIds;
using Aurena.Playlists.Data.Repository;
using Aurena.Playlists.SmartPlaylists;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aurena.Playlists.Tests;

public sealed class PlayHistoryServiceTests : IDisposable
{
    private const string Source = "album";

    private readonly SqliteConnection _connection;
    private readonly ServiceProvider _provider;

    public PlayHistoryServiceTests()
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

    private IPlayHistoryService NewService()
    {
        return new PlayHistoryService(
            _provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<PlayHistoryService>.Instance);
    }

    [Fact]
    public async Task RecordPlay_creates_then_increments_count()
    {
        var service = NewService();
        var id = TrackId.Generate();

        await service.RecordPlayAsync(Source, id);
        await service.RecordPlayAsync(Source, id);

        Assert.Equal(2, service.GetPlayCount(Source, id));
    }

    [Fact]
    public async Task RecordPlay_sets_last_played()
    {
        var service = NewService();
        var id = TrackId.Generate();

        await service.RecordPlayAsync(Source, id);

        Assert.NotNull(service.GetLastPlayed(Source, id));
    }

    [Fact]
    public async Task Unplayed_track_has_zero_count_and_null_last_played()
    {
        // Prime the (empty) cache first, as a startup initializer would, so the synchronous reads
        // below take the lock-free fast path rather than the assert-guarded blocking load.
        var service = NewService();
        await service.LoadAsync();
        var id = TrackId.Generate();

        Assert.Equal(0, service.GetPlayCount(Source, id));
        Assert.Null(service.GetLastPlayed(Source, id));
    }

    [Fact]
    public async Task LoadAsync_hydrates_from_storage()
    {
        var id = TrackId.Generate();
        await NewService().RecordPlayAsync(Source, id);
        var fresh = NewService();

        await fresh.LoadAsync();

        Assert.Equal(1, fresh.GetPlayCount(Source, id));
    }
}