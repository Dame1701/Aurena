// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Platforms;
using Aurena.Core.TypedIds;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Data.Repository;

namespace RetroFormats.Plugin.Tests;

// Deleting a single collection must remove the collection row AND every subsong it holds, returning the
// removed track ids. The collection→track relationship is DeleteBehavior.SetNull, so a naive
// context.Collections.Remove would leave the tracks behind as orphans with a null CollectionId — these
// exercise the explicit track removal against a real (in-memory) SQLite database.
public sealed class RetroRepositoryDeleteTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<RetroContext> _options;

    public RetroRepositoryDeleteTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();
        _options = new DbContextOptionsBuilder<RetroContext>().UseSqlite(_connection).Options;

        using var context = new RetroContext(_options);
        context.Database.EnsureCreated();
    }

    public void Dispose() => _connection.Dispose();

    [Fact]
    public async Task Deleting_a_collection_removes_the_collection_and_all_its_subsongs()
    {
        var collection = RetroCollectionId.Generate();
        var t1 = Track("disk/song1.sid", collection, ComputerPlatform.C64);
        var t2 = Track("disk/song2.sid", collection, ComputerPlatform.C64);
        await SeedAsync(Collection(collection), t1, t2);

        IReadOnlyList<TrackId> removed;
        await using (var context = new RetroContext(_options))
        {
            removed = await new RetroRepository(context).DeleteCollectionAsync(collection);
            await context.SaveChangesAsync();
        }

        Assert.Equal(2, removed.Count);
        Assert.Contains(t1.Id, removed);
        Assert.Contains(t2.Id, removed);

        await using var verify = new RetroContext(_options);
        Assert.Empty(await verify.Collections.ToListAsync());
        // The subsongs are gone — not merely detached from the collection (which SetNull would leave behind).
        Assert.Empty(await verify.Tracks.ToListAsync());
    }

    [Fact]
    public async Task Deleting_one_collection_leaves_another_collections_subsongs_intact()
    {
        var target = RetroCollectionId.Generate();
        var other = RetroCollectionId.Generate();
        var targetTrack = Track("target/a.sid", target, ComputerPlatform.C64);
        var otherTrack = Track("other/b.sid", other, ComputerPlatform.C64);
        await SeedAsync(Collection(target), targetTrack);
        await SeedAsync(Collection(other), otherTrack);

        await using (var context = new RetroContext(_options))
        {
            await new RetroRepository(context).DeleteCollectionAsync(target);
            await context.SaveChangesAsync();
        }

        await using var verify = new RetroContext(_options);
        Assert.Equal(other, Assert.Single(await verify.Collections.ToListAsync()).Id);
        Assert.Equal(otherTrack.Id, Assert.Single(await verify.Tracks.ToListAsync()).Id);
    }

    [Fact]
    public async Task Deleting_a_missing_collection_returns_no_removed_ids()
    {
        await using var context = new RetroContext(_options);
        var removed = await new RetroRepository(context).DeleteCollectionAsync(RetroCollectionId.Generate());

        Assert.Empty(removed);
    }

    private static RetroCollection Collection(RetroCollectionId id)
        => new()
        {
            Id = id,
            Name = "Disk",
            DirectoryPath = "Disk"
        };

    private static RetroTrack Track(string filePath, RetroCollectionId collection, ComputerPlatform platform)
        => new(filePath)
        {
            CollectionId = collection,
            Platform = platform
        };

    private async Task SeedAsync(RetroCollection collection, params RetroTrack[] tracks)
    {
        await using var context = new RetroContext(_options);
        context.Collections.Add(collection);
        context.Tracks.AddRange(tracks);
        await context.SaveChangesAsync();
    }
}