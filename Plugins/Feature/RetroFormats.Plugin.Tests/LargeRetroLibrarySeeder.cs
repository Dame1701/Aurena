// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Diagnostics;
using Aurena.Core;
using Aurena.Core.TypedIds;
using Microsoft.EntityFrameworkCore;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Data.Repository;

namespace RetroFormats.Plugin.Tests;

// Manual dev utility (NOT a normal test): seeds a large synthetic retro library into a SQLite DB so the
// HVSC-scale grid/startup scaling work can be measured against realistic data (HVSC ≈ 58k SID subsongs
// across a few thousand directories). Inert unless AURENA_RETRO_SEED_TRACKS is set, so the regular suite
// never touches a real database.
//
//   AURENA_RETRO_SEED_TRACKS=58000 dotnet test --filter Seed_LargeRetroLibrary
//
// Writes to AURENA_RETRO_SEED_DB if set, otherwise the app's real DB (AurenaPaths.DatabasePath) so the
// next launch picks it up. A retro collection = one directory, so this builds many small collections
// (8-20 subsongs each) rather than a few large ones, matching how HVSC actually lays out.
public sealed class LargeRetroLibrarySeeder
{
    [Fact]
    public async Task Seed_LargeRetroLibrary()
    {
        var countSetting = Environment.GetEnvironmentVariable("AURENA_RETRO_SEED_TRACKS");
        if (string.IsNullOrWhiteSpace(countSetting))
        {
            // Gate: unset in the normal suite → no-op so this never mutates a database by accident.
            return;
        }

        var targetTracks = int.Parse(countSetting);
        var dbPath = Environment.GetEnvironmentVariable("AURENA_RETRO_SEED_DB") ?? AurenaPaths.DatabasePath;
        Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);

        Console.WriteLine($"Seeding ~{targetTracks:N0} retro subsongs into {dbPath}");
        var stopwatch = Stopwatch.StartNew();

        var options = new DbContextOptionsBuilder<RetroContext>()
            .UseSqlite($"Data Source={dbPath}", sqlite => sqlite
                .MigrationsHistoryTable("__RetroPluginMigrationsHistory")
                .MigrationsAssembly(typeof(RetroContext).Assembly.GetName().Name))
            .Options;

        await using var context = new RetroContext(options);
        await context.Database.MigrateAsync();

        // Seeding appends to whatever is already there, so measure the delta rather than assuming
        // an empty database.
        var initialCollections = await context.Set<RetroCollection>().CountAsync();

        var random = new Random(20260616);
        var poolId = MediaPoolId.Generate();

        // Bulk insert with change detection off and a cleared tracker per batch so memory and time
        // stay flat across the whole run.
        context.ChangeTracker.AutoDetectChangesEnabled = false;
        const int batchSize = 500;
        var trackTotal = 0L;
        var collectionCount = 0;

        while (trackTotal < targetTracks)
        {
            var directoryPath = $"Composers/Composer {collectionCount / 50:D3}/Tune {collectionCount:D5}";
            var collection = new RetroCollection
            {
                Name = $"Tune {collectionCount:D5}",
                DirectoryPath = directoryPath,
                MediaPoolId = poolId
            };

            var subsongCount = random.Next(8, 21);
            for (var s = 0; s < subsongCount; s++)
            {
                collection.Tracks.Add(new RetroTrack($"{directoryPath}/track.sid")
                {
                    CollectionId = collection.Id,
                    MediaPoolId = poolId,
                    Name = subsongCount > 1 ? $"Sub song {s + 1}" : collection.Name,
                    Index = s + 1,
                    SubsongIndex = s,
                    Duration = TimeSpan.FromSeconds(random.Next(5, 300)),
                    DateAdded = DateTime.UtcNow.AddDays(-random.Next(0, 3650))
                });
            }

            trackTotal += subsongCount;
            collectionCount++;
            context.Add(collection);

            if (collectionCount % batchSize == 0)
            {
                await context.SaveChangesAsync();
                context.ChangeTracker.Clear();
                Console.WriteLine(
                    $"  {collectionCount:N0} collections, {trackTotal:N0} subsongs ({stopwatch.Elapsed.TotalSeconds:F1}s)");
            }
        }

        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        stopwatch.Stop();
        Console.WriteLine(
            $"Done: {collectionCount:N0} collections, {trackTotal:N0} subsongs in {stopwatch.Elapsed.TotalSeconds:F1}s → {dbPath}");

        Assert.Equal(initialCollections + collectionCount, await context.Set<RetroCollection>().CountAsync());
    }
}