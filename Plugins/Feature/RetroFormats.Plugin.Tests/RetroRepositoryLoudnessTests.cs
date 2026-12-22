// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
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

        var rows = await LoadAsync(repo => repo.GetLoudnessTracksInPoolsAsync(new HashSet<MediaPoolId>
        {
            poolA
        }));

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
            repo.GetLoudnessTracksInPoolsAsync(new HashSet<MediaPoolId>
            {
                pool
            })));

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

    // The analyse-this-collection action measures one collection, so its read must be collection-scoped: a
    // C64 pool holds tens of thousands of subsongs and the action asks about a handful of them.
    [Fact]
    public async Task GetLoudnessTracksInCollection_returns_only_that_collections_tracks()
    {
        var pool = MediaPoolId.Generate();
        var wanted = RetroCollectionId.Generate();
        var other = RetroCollectionId.Generate();
        await SeedAsync(
            CollectedTrack("A/Cybernoid.sid", pool, wanted, 90),
            CollectedTrack("A/Sanxion.sid", pool, wanted, 120),
            CollectedTrack("B/Delta.sid", pool, other, 100));

        var rows = await LoadAsync(repo => repo.GetLoudnessTracksInCollectionAsync(wanted));

        Assert.Equal(2, rows.Count);
        Assert.DoesNotContain(rows, r => r.FilePath == "B/Delta.sid");
    }

    [Fact]
    public async Task GetLoudnessTracksInCollection_projects_the_fields_grouping_needs()
    {
        var pool = MediaPoolId.Generate();
        var collection = RetroCollectionId.Generate();
        var seeded = CollectedTrack("Delta.sid", pool, collection, 100);
        await SeedAsync(seeded);

        var row = Assert.Single(await LoadAsync(repo => repo.GetLoudnessTracksInCollectionAsync(collection)));

        Assert.Equal(seeded.Id, row.Id);
        Assert.Equal(pool, row.MediaPoolId);
        Assert.Equal("Delta.sid", row.FilePath);
        Assert.Equal(TimeSpan.FromSeconds(100), row.Duration);
    }

    [Fact]
    public async Task GetFileSignatures_collapses_a_modules_subsongs_to_one_row_per_file()
    {
        // Three subsongs of one module (shared file, ticks, size, collection) plus a second module — the walk
        // needs one signature per file, not per subsong, so the query must DISTINCT them down.
        var pool = MediaPoolId.Generate();
        var collection = RetroCollectionId.Generate();
        await SeedAsync(
            SignedTrack("A/Tune.sid", pool, collection, 0, 111, 4096),
            SignedTrack("A/Tune.sid", pool, collection, 1, 111, 4096),
            SignedTrack("A/Tune.sid", pool, collection, 2, 111, 4096),
            SignedTrack("A/Other.sid", pool, collection, 0, 222, 8192));

        var rows = await LoadSignaturesAsync(new HashSet<MediaPoolId>
        {
            pool
        });

        Assert.Equal(2, rows.Count);
        var tune = Assert.Single(rows, r => r.FilePath == "A/Tune.sid");
        Assert.Equal(111, tune.ModifiedTicks);
        Assert.Equal(4096, tune.SizeBytes);
        Assert.Equal(collection, tune.CollectionId);
    }

    [Fact]
    public async Task GetFileSignatures_returns_only_the_requested_pools()
    {
        var poolA = MediaPoolId.Generate();
        var poolB = MediaPoolId.Generate();
        await SeedAsync(
            SignedTrack("A/Tune.sid", poolA, RetroCollectionId.Generate(), 0, 1, 1),
            SignedTrack("B/Tune.sid", poolB, RetroCollectionId.Generate(), 0, 2, 2));

        var rows = await LoadSignaturesAsync(new HashSet<MediaPoolId>
        {
            poolA
        });

        var only = Assert.Single(rows);
        Assert.Equal("A/Tune.sid", only.FilePath);
    }

    // Deleting a media pool must hard-cascade its content out of the database — the whole point is that no
    // orphaned rows (pointing at a pool that no longer exists) linger. Both tracks and collections go, and
    // only the removed pool's; another pool's rows are untouched.
    [Fact]
    public async Task RemovePool_hard_deletes_only_that_pools_tracks_and_collections()
    {
        var poolA = MediaPoolId.Generate();
        var poolB = MediaPoolId.Generate();
        var collectionA = RetroCollectionId.Generate();
        var collectionB = RetroCollectionId.Generate();
        await SeedCollectionsAsync(Collection(collectionA, poolA), Collection(collectionB, poolB));
        await SeedAsync(
            Track("A/One.sid", poolA, 90),
            Track("A/Two.sid", poolA, 90),
            Track("B/Three.sid", poolB, 90));

        await using (var context = new RetroContext(_options))
        {
            var repo = new RetroRepository(context);

            // The ids handed to the search-index prune first, then the rows removed.
            var (trackIds, collectionIds) = await repo.GetPoolContentIdsAsync(poolA);
            Assert.Equal(2, trackIds.Count);
            Assert.Equal(collectionA, Assert.Single(collectionIds));

            await repo.RemovePoolAsync(poolA);
        }

        await using var verify = new RetroContext(_options);
        Assert.Empty(await verify.Tracks.Where(t => t.MediaPoolId == poolA).ToListAsync());
        Assert.Empty(await verify.Collections.Where(c => c.MediaPoolId == poolA).ToListAsync());
        // Pool B is untouched.
        Assert.Single(await verify.Tracks.Where(t => t.MediaPoolId == poolB).ToListAsync());
        Assert.Single(await verify.Collections.Where(c => c.MediaPoolId == poolB).ToListAsync());
    }

    [Fact]
    public async Task CountTracksInPool_counts_only_the_requested_pool()
    {
        var poolA = MediaPoolId.Generate();
        var poolB = MediaPoolId.Generate();
        await SeedAsync(
            Track("A/One.sid", poolA, 1), Track("A/Two.sid", poolA, 1), Track("B/Three.sid", poolB, 1));

        await using var context = new RetroContext(_options);
        Assert.Equal(2, await new RetroRepository(context).CountTracksInPoolAsync(poolA));
    }

    private static RetroCollection Collection(RetroCollectionId id, MediaPoolId pool)
        => new()
        {
            Id = id,
            MediaPoolId = pool,
            Name = "Disk",
            DirectoryPath = "Disk"
        };

    private async Task SeedCollectionsAsync(params RetroCollection[] collections)
    {
        await using var context = new RetroContext(_options);
        context.Collections.AddRange(collections);
        await context.SaveChangesAsync();
    }

    private static RetroTrack Track(string filePath, MediaPoolId pool, double seconds)
        => new(filePath)
        {
            MediaPoolId = pool,
            Duration = TimeSpan.FromSeconds(seconds)
        };

    private static RetroTrack CollectedTrack(
        string filePath, MediaPoolId pool, RetroCollectionId collection, double seconds)
        => new(filePath)
        {
            MediaPoolId = pool,
            CollectionId = collection,
            Duration = TimeSpan.FromSeconds(seconds)
        };

    private static RetroTrack SignedTrack(
        string filePath, MediaPoolId pool, RetroCollectionId collection, int subsong, long ticks, long size)
        => new(filePath)
        {
            MediaPoolId = pool,
            CollectionId = collection,
            SubsongIndex = subsong,
            FileModifiedTicks = ticks,
            FileSizeBytes = size
        };

    private async Task<List<RetroFileSignature>> LoadSignaturesAsync(IReadOnlySet<MediaPoolId> pools)
    {
        await using var context = new RetroContext(_options);
        return await new RetroRepository(context).GetFileSignaturesInPoolsAsync(pools);
    }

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