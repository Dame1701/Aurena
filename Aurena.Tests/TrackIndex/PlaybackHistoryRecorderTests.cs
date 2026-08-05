// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Aurena.Infrastructure.Data.TrackIndex;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aurena.Tests.TrackIndex;

// PlaybackHistoryRecorder is the kernel's single play-history write site: on each MediaEngineTrackChangedEvent
// it records a play (count + last-played) for the now-current track in Idx_TrackPlayHistory. These pin the
// find-or-insert increment the smart-playlist play-count/last-played facets read back.
public sealed class PlaybackHistoryRecorderTests : IDisposable
{
    private static readonly SourceId Source = SharedTestData.Source;

    private readonly SyncBus _bus = new();
    private readonly SqliteConnection _connection;
    private readonly ServiceProvider _provider;

    public PlaybackHistoryRecorderTests()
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

    // Subscribes a recorder to the bus; the SyncBus dispatches published events inline so RecordPlay has
    // completed by the time Publish returns.
    private void StartRecorder()
    {
        var recorder = new PlaybackHistoryRecorder(
            _bus, _provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<PlaybackHistoryRecorder>.Instance);
        recorder.StartAsync(CancellationToken.None).GetAwaiter().GetResult();
    }

    private static MediaEngineTrackChangedEvent Played(TrackId id)
    {
        var snapshot = TrackCollectionSnapshot.From(
            SharedTestData.Album(tracks: SharedTestData.Track(id: id, sourceId: Source)));
        return new MediaEngineTrackChangedEvent(snapshot, 0);
    }

    private AurenaContext NewContext()
        => new(new DbContextOptionsBuilder<AurenaContext>().UseSqlite(_connection).Options);

    [Fact]
    public async Task Records_first_play_as_count_one()
    {
        var id = TrackId.Generate();
        StartRecorder();

        _bus.Publish(Played(id));

        await using var ctx = NewContext();
        var row = await ctx.TrackPlayHistory.SingleAsync(x => x.SourceId == Source && x.TrackId == id);
        Assert.Equal(1, row.PlayCount);
    }

    [Fact]
    public async Task Increments_play_count_on_repeat()
    {
        var id = TrackId.Generate();
        StartRecorder();

        _bus.Publish(Played(id));
        _bus.Publish(Played(id));
        _bus.Publish(Played(id));

        await using var ctx = NewContext();
        Assert.Equal(3, (await ctx.TrackPlayHistory.SingleAsync(x => x.TrackId == id)).PlayCount);
    }

    [Fact]
    public async Task Ignores_a_track_with_no_source()
    {
        StartRecorder();

        var snapshot = TrackCollectionSnapshot.From(
            SharedTestData.Album(tracks: SharedTestData.Track(sourceId: SourceId.Empty)));
        _bus.Publish(new MediaEngineTrackChangedEvent(snapshot, 0));

        await using var ctx = NewContext();
        Assert.False(await ctx.TrackPlayHistory.AnyAsync());
    }
}