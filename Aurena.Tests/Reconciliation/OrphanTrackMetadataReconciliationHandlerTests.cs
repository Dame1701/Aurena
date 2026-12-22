// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Aurena.Core.Models;
using Aurena.Core.TrackIndex;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Aurena.Infrastructure.Data.Reconciliation;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Tests.Reconciliation;

// The sweep deletes per-track metadata (ratings/favourites/loudness) whose track no longer exists in its
// source, keeping a live track's metadata and never touching a source whose plugin isn't loaded this run.
// Exercised against a real (in-memory) AurenaContext with fake sources standing in for the plugins.
public sealed class OrphanTrackMetadataReconciliationHandlerTests : IDisposable
{
    private static readonly SourceId AlbumSource = SourceId.Generate();
    private static readonly SourceId RetroSource = SourceId.Generate();

    private readonly SqliteConnection _connection;
    private readonly ServiceProvider _provider;

    public OrphanTrackMetadataReconciliationHandlerTests()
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

    [Fact]
    public async Task Deletes_metadata_whose_track_is_gone_but_keeps_the_live_ones()
    {
        var live = TrackId.Generate();
        var orphan = TrackId.Generate();
        await SeedAsync(
            Rating(AlbumSource, live), Rating(AlbumSource, orphan),
            Favourite(AlbumSource, orphan),
            Loudness(AlbumSource, live), Loudness(AlbumSource, orphan),
            PlayHistory(AlbumSource, live), PlayHistory(AlbumSource, orphan));

        // The album source still holds only the live track.
        await RunSweepAsync(new FakeSource(AlbumSource, live));

        await using var ctx = NewContext();
        Assert.Equal([live], await ctx.TrackRatings.Select(r => r.TrackId).ToListAsync());
        Assert.Empty(await ctx.TrackFavourites.ToListAsync());
        Assert.Equal([live], await ctx.TrackLoudnesses.Select(l => l.TrackId).ToListAsync());
        Assert.Equal([live], await ctx.TrackPlayHistory.Select(p => p.TrackId).ToListAsync());
    }

    [Fact]
    public async Task Leaves_metadata_untouched_when_its_source_has_no_registered_provider()
    {
        // Retro isn't loaded this run (no ITrackSource for it), so we can't prove its rows are orphaned —
        // they must survive, even though the retro track doesn't resolve. Only the album orphan goes.
        var retroTrack = TrackId.Generate();
        var albumOrphan = TrackId.Generate();
        await SeedAsync(Rating(RetroSource, retroTrack), Rating(AlbumSource, albumOrphan));

        await RunSweepAsync(new FakeSource(AlbumSource)); // album source present, holds nothing; no retro source

        await using var ctx = NewContext();
        var remaining = await ctx.TrackRatings.Select(r => r.TrackId).ToListAsync();
        Assert.Equal([retroTrack], remaining);
    }

    [Fact]
    public async Task Is_idempotent_and_a_no_op_when_nothing_is_orphaned()
    {
        var a = TrackId.Generate();
        var b = TrackId.Generate();
        await SeedAsync(Rating(AlbumSource, a), Loudness(RetroSource, b));
        var sources = new ITrackSource[]
        {
            new FakeSource(AlbumSource, a),
            new FakeSource(RetroSource, b)
        };

        await RunSweepAsync(sources);
        await RunSweepAsync(sources); // second pass must change nothing

        await using var ctx = NewContext();
        Assert.Equal(1, await ctx.TrackRatings.CountAsync());
        Assert.Equal(1, await ctx.TrackLoudnesses.CountAsync());
    }

    private async Task RunSweepAsync(params ITrackSource[] sources)
    {
        var services = new ServiceCollection();
        services.AddDbContext<AurenaContext>(o => o.UseSqlite(_connection));
        foreach (var source in sources)
        {
            services.AddSingleton(source);
        }

        await using var provider = services.BuildServiceProvider();
        var handler = new OrphanTrackMetadataReconciliationHandler(
            provider.GetRequiredService<IServiceScopeFactory>());
        await handler.ReconcileAsync("all");
    }

    private AurenaContext NewContext()
        => new(new DbContextOptionsBuilder<AurenaContext>().UseSqlite(_connection).Options);

    private async Task SeedAsync(params object[] rows)
    {
        await using var ctx = NewContext();
        ctx.AddRange(rows);
        await ctx.SaveChangesAsync();
    }

    private static TrackRating Rating(SourceId source, TrackId track)
        => new()
        {
            SourceId = source,
            TrackId = track,
            Rating = 4,
            UpdatedUtc = DateTime.UtcNow
        };

    private static TrackFavourite Favourite(SourceId source, TrackId track)
        => new()
        {
            SourceId = source,
            TrackId = track,
            AddedUtc = DateTime.UtcNow
        };

    private static TrackLoudness Loudness(SourceId source, TrackId track)
        => new()
        {
            SourceId = source,
            TrackId = track,
            TrackGainDb = -3,
            AlbumGainDb = -2
        };

    private static TrackPlayHistoryRow PlayHistory(SourceId source, TrackId track)
        => new()
        {
            SourceId = source,
            TrackId = track,
            PlayCount = 3,
            LastPlayedUtc = DateTime.UtcNow
        };

    // Stands in for a plugin's ITrackSource: it "holds" a fixed set of ids and reports existence over them.
    private sealed class FakeSource(SourceId sourceId, params TrackId[] held) : ITrackSource
    {
        private readonly HashSet<string> _held = held.Select(t => t.ToString()).ToHashSet();

        public SourceId SourceId => sourceId;

        public Task<ITrack?> ResolveAsync(string trackId) => Task.FromResult<ITrack?>(null);

        public Task<IReadOnlySet<string>> FilterExistingAsync(
            IReadOnlyList<string> trackIds, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlySet<string>>(trackIds.Where(_held.Contains).ToHashSet());
    }
}