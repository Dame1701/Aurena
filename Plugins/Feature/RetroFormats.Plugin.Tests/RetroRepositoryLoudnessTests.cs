// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.TypedIds;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Data.Repository;

namespace RetroFormats.Plugin.Tests;

// The deep-loudness enumeration must read only the pools being analysed — a resume/re-scan that loaded the
// whole library's tracks (every pool, every column, change-tracked) is what left the Scan tab sitting on
// "Resuming…" for minutes. GetLoudnessTracksInPoolsAsync pushes the pool filter into the query so a pool's
// analysis never materialises another pool's tracks. Exercised against a real (in-memory) SQLite database.
public sealed class RetroRepositoryLoudnessTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<RetroContext> _options;

    public RetroRepositoryLoudnessTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();
        _options = new DbContextOptionsBuilder<RetroContext>().UseSqlite(_connection).Options;

        using var context = new RetroContext(_options);
        context.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _connection.Dispose();
    }

    [Fact]
    public async Task GetLoudnessTracksInPools_returns_only_the_requested_pools_tracks()
    {
        var poolA = MediaPoolId.Generate();
        var poolB = MediaPoolId.Generate();
        await SeedAsync(
            Track("A/Cybernoid.sid", poolA, 90),
            Track("A/Sanxion.sid", poolA, 120),
            Track("B/Delta.sid", poolB, 100));

        var rows = await LoadAsync(repo => repo.GetLoudnessTracksInPoolsAsync(new HashSet<MediaPoolId> { poolA }));

        Assert.Equal(2, rows.Count);
        Assert.All(rows, r => Assert.Equal(poolA, r.MediaPoolId));
        Assert.DoesNotContain(rows, r => r.FilePath == "B/Delta.sid");
    }

    [Fact]
    public async Task GetLoudnessTracksInPools_projects_the_fields_grouping_needs()
    {
        var pool = MediaPoolId.Generate();
        var seeded = Track("Delta.sid", pool, 100);
        await SeedAsync(seeded);

        var row = Assert.Single(await LoadAsync(repo =>
            repo.GetLoudnessTracksInPoolsAsync(new HashSet<MediaPoolId> { pool })));

        Assert.Equal(seeded.Id, row.Id);
        Assert.Equal(pool, row.MediaPoolId);
        Assert.Equal("Delta.sid", row.FilePath);
        Assert.Equal(TimeSpan.FromSeconds(100), row.Duration);
    }

    [Fact]
    public async Task GetLoudnessTracksInPools_returns_nothing_for_an_empty_pool_set()
    {
        await SeedAsync(Track("Delta.sid", MediaPoolId.Generate(), 100));

        var rows = await LoadAsync(repo => repo.GetLoudnessTracksInPoolsAsync(new HashSet<MediaPoolId>()));

        Assert.Empty(rows);
    }

    private static RetroTrack Track(string filePath, MediaPoolId pool, double seconds)
        => new(filePath) { MediaPoolId = pool, Duration = TimeSpan.FromSeconds(seconds) };

    private async Task SeedAsync(params RetroTrack[] tracks)
    {
        await using var context = new RetroContext(_options);
        context.Tracks.AddRange(tracks);
        await context.SaveChangesAsync();
    }

    private async Task<List<RetroLoudnessTrack>> LoadAsync(
        Func<RetroRepository, Task<List<RetroLoudnessTrack>>> query)
    {
        await using var context = new RetroContext(_options);
        return await query(new RetroRepository(context));
    }
}
