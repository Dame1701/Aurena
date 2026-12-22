// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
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

// PlaybackHistoryRecorder is the kernel's single play-history write site: on each TrackChangedEvent it records
// a play (count + last-played) for the now-current track (resolved from the collection the event carries) in
// Idx_TrackPlayHistory. These pin the find-or-insert increment the smart-playlist play-count/last-played
// facets read back.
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

    // A single-track album becoming current, as AudioPlayService announces it: a TrackChangedEvent carrying
    // the collection the index points into.
    private void Play(TrackId id)
    {
        var snapshot = TrackCollectionSnapshot.From(
            SharedTestData.Album(tracks: SharedTestData.Track(id: id, sourceId: Source)));
        _bus.Publish(new TrackChangedEvent(0, snapshot));
    }

    private AurenaContext NewContext()
        => new(new DbContextOptionsBuilder<AurenaContext>().UseSqlite(_connection).Options);

    [Fact]
    public async Task Records_first_play_as_count_one()
    {
        var id = TrackId.Generate();
        StartRecorder();

        Play(id);

        await using var ctx = NewContext();
        var row = await ctx.TrackPlayHistory.SingleAsync(x => x.SourceId == Source && x.TrackId == id);
        Assert.Equal(1, row.PlayCount);
    }

    [Fact]
    public async Task Increments_play_count_on_repeat()
    {
        var id = TrackId.Generate();
        StartRecorder();

        Play(id);
        Play(id);
        Play(id);

        await using var ctx = NewContext();
        Assert.Equal(3, (await ctx.TrackPlayHistory.SingleAsync(x => x.TrackId == id)).PlayCount);
    }

    [Fact]
    public async Task Records_the_next_album_track_reached_by_natural_advance()
    {
        // A track that starts because the previous one ended still fires a TrackChangedEvent, carrying the same
        // album and the new index. Recording must still happen, or album playthroughs undercount.
        var first = TrackId.Generate();
        var second = TrackId.Generate();
        var album = TrackCollectionSnapshot.From(SharedTestData.Album(tracks:
            [SharedTestData.Track(id: first, sourceId: Source), SharedTestData.Track(id: second, sourceId: Source)]));
        StartRecorder();

        _bus.Publish(new TrackChangedEvent(0, album));
        _bus.Publish(new TrackChangedEvent(1, album)); // natural advance to track 2

        await using var ctx = NewContext();
        Assert.Equal(1, (await ctx.TrackPlayHistory.SingleAsync(x => x.TrackId == second)).PlayCount);
    }

    [Fact]
    public async Task Records_a_queued_track_from_a_different_collection()
    {
        // The Up Next bug: a queued track from a DIFFERENT collection drains by natural advance — a
        // TrackChangedEvent only, carrying that other collection. Resolving its index against the last cached
        // collection records the wrong track (or nothing); it must record the track the carried collection holds.
        var albumTrack = TrackId.Generate();
        var queuedTrack = TrackId.Generate();
        var album = TrackCollectionSnapshot.From(
            SharedTestData.Album(tracks: SharedTestData.Track(id: albumTrack, sourceId: Source)));
        var queued = TrackCollectionSnapshot.From(
            SharedTestData.Album(tracks: SharedTestData.Track(id: queuedTrack, sourceId: Source)));
        StartRecorder();

        _bus.Publish(new TrackChangedEvent(0, album));
        _bus.Publish(new TrackChangedEvent(0, queued)); // cross-collection natural advance

        await using var ctx = NewContext();
        Assert.Equal(1, (await ctx.TrackPlayHistory.SingleAsync(x => x.TrackId == queuedTrack)).PlayCount);
    }

    [Fact]
    public async Task Ignores_a_track_with_no_source()
    {
        StartRecorder();

        var snapshot = TrackCollectionSnapshot.From(
            SharedTestData.Album(tracks: SharedTestData.Track(sourceId: SourceId.Empty)));
        _bus.Publish(new TrackChangedEvent(0, snapshot));

        await using var ctx = NewContext();
        Assert.False(await ctx.TrackPlayHistory.AnyAsync());
    }

    [Fact]
    public async Task Records_a_play_reported_by_a_remote_scrobble()
    {
        var id = TrackId.Generate();
        StartRecorder();

        _bus.Publish(new RemotePlaybackScrobbledEvent(
            Source, id, "Track", "Artist", "Album", TimeSpan.FromMinutes(4), DateTime.UtcNow));

        await using var ctx = NewContext();
        var row = await ctx.TrackPlayHistory.SingleAsync(x => x.SourceId == Source && x.TrackId == id);
        Assert.Equal(1, row.PlayCount);
    }
}