// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Diagnostics;
using Albums.Plugin.Data;
using Albums.Plugin.Data.Repository;
using Aurena.Core;
using Aurena.Core.TypedIds;
using Microsoft.EntityFrameworkCore;
using AlbumEntity = Albums.Plugin.Data.Models.Album;
using ArtistEntity = Albums.Plugin.Data.Models.Artist;
using TrackEntity = Albums.Plugin.Data.Models.AlbumTrack;

namespace Albums.Plugin.Tests;

// Manual dev utility (NOT a normal test): seeds a large synthetic album library into a SQLite DB so
// the grid/startup scaling work can be measured against realistic data. Inert unless AURENA_SEED_COUNT
// is set, so the regular suite never touches a real database.
//
//   AURENA_SEED_COUNT=100000 dotnet test --filter Seed_LargeLibrary
//
// Writes to AURENA_SEED_DB if set, otherwise the app's real DB (AurenaPaths.DatabasePath) so the next
// launch picks it up. Artwork/files are not created — albums show placeholder art, which is fine for
// memory/startup profiling.
public sealed class LargeLibrarySeeder
{
    [Fact]
    public async Task Seed_LargeLibrary()
    {
        var countSetting = Environment.GetEnvironmentVariable("AURENA_SEED_COUNT");
        if (string.IsNullOrWhiteSpace(countSetting))
        {
            // Gate: unset in the normal suite → no-op so this never mutates a database by accident.
            return;
        }

        var albumCount = int.Parse(countSetting);
        var dbPath = Environment.GetEnvironmentVariable("AURENA_SEED_DB") ?? AurenaPaths.DatabasePath;
        Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);

        Console.WriteLine($"Seeding {albumCount:N0} albums into {dbPath}");
        var stopwatch = Stopwatch.StartNew();

        var options = new DbContextOptionsBuilder<AlbumContext>()
            .UseSqlite($"Data Source={dbPath}", sqlite => sqlite
                .MigrationsHistoryTable("__AlbumPluginMigrationsHistory")
                .MigrationsAssembly(typeof(AlbumContext).Assembly.GetName().Name))
            .Options;

        await using var context = new AlbumContext(options);
        await context.Database.MigrateAsync();

        // Seeding appends to whatever is already there, so measure the delta rather than assuming
        // an empty database.
        var initialCount = await context.Set<AlbumEntity>().CountAsync();

        var random = new Random(20260610);
        var poolId = MediaPoolId.Generate();

        // A realistic spread: several albums per artist rather than one artist each.
        var artistCount = Math.Max(1, albumCount / 12);
        var artists = new List<ArtistEntity>(artistCount);
        for (var i = 0; i < artistCount; i++)
        {
            var artistName = $"Artist {i:D5}";
            artists.Add(new ArtistEntity(artistName)
            {
                SortName = AlbumSortKey.For(artistName)
            });
        }

        context.AddRange(artists);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();
        Console.WriteLine($"  {artistCount:N0} artists inserted ({stopwatch.Elapsed.TotalSeconds:F1}s)");

        // Bulk insert with change detection off and a cleared tracker per batch so memory and time
        // stay flat across the whole run.
        context.ChangeTracker.AutoDetectChangesEnabled = false;
        const int batchSize = 500;
        var trackTotal = 0L;

        for (var i = 0; i < albumCount; i++)
        {
            var artist = artists[random.Next(artists.Count)];
            var albumName = $"Album {i:D6}";
            var directoryPath = $"{artist.Name}/{albumName}";

            var album = new AlbumEntity(albumName, artist.Name, (uint)random.Next(1960, 2025))
            {
                ArtistId = artist.Id,
                SortName = AlbumSortKey.For(albumName),
                MediaPoolId = poolId,
                DirectoryPath = directoryPath,
                DateAdded = DateTime.UtcNow.AddDays(-random.Next(0, 3650))
            };

            var trackCount = random.Next(8, 17);
            for (var t = 1; t <= trackCount; t++)
            {
                album.Tracks.Add(new TrackEntity($"{directoryPath}/{t:D2} Track.flac")
                {
                    AlbumId = album.Id,
                    MediaPoolId = poolId,
                    Name = $"Track {t:D2}",
                    Index = t,
                    DiscNumber = 1,
                    Duration = TimeSpan.FromSeconds(random.Next(120, 360))
                });
            }

            trackTotal += trackCount;
            context.Add(album);

            if ((i + 1) % batchSize == 0)
            {
                await context.SaveChangesAsync();
                context.ChangeTracker.Clear();
                Console.WriteLine($"  {i + 1:N0}/{albumCount:N0} albums ({stopwatch.Elapsed.TotalSeconds:F1}s)");
            }
        }

        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        stopwatch.Stop();
        Console.WriteLine(
            $"Done: {albumCount:N0} albums, {trackTotal:N0} tracks in {stopwatch.Elapsed.TotalSeconds:F1}s → {dbPath}");

        Assert.Equal(initialCount + albumCount, await context.Set<AlbumEntity>().CountAsync());
    }
}