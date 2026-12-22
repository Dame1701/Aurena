// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Aurena.Testing;
using Aurena.UI;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Data.Repository;
using RetroFormats.Plugin.Registry;
using RetroFormats.Plugin.Scan;
using RetroFormats.Plugin.Search;
using RetroFormats.Plugin.Settings;

namespace RetroFormats.Plugin.Tests;

// RetroScanService scans media-pool directories for retro module files and reconciles them against the
// DB. The module-parsing path needs real tracker/SID files, so these tests focus on the parts that are
// behaviourally observable without them: the grid summary stream + on-demand single-collection
// hydrate (DB read + ordering + path resolution + duration filtering) and the Begin/Complete scan
// lifecycle's orphan reconciliation, driven against an in-memory RetroContext with empty or non-retro
// pool directories (nothing to parse).
public sealed class RetroScanServiceTests : IDisposable
{
    private readonly SyncBus _bus = new();
    private readonly SqliteConnection _connection;
    private readonly IMediaPoolService _mediaPool = Substitute.For<IMediaPoolService>();
    private readonly ServiceProvider _provider;
    private readonly RetroSearchService _searchService;
    private readonly List<string> _tempDirs = [];

    public RetroScanServiceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();
        var services = new ServiceCollection();
        services.AddDbContext<RetroContext>(o => o.UseSqlite(_connection));
        services.AddScoped<RetroRepository>();
        services.AddUnitOfWork<RetroContext>();
        _provider = services.BuildServiceProvider();
        using var scope = _provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<RetroContext>().Database.EnsureCreated();

        var indexRoot = Path.Combine(Path.GetTempPath(), $"aurena-retro-idx-{Guid.NewGuid():N}");
        _tempDirs.Add(indexRoot);
        _searchService = new RetroSearchService(indexRoot);
    }

    public void Dispose()
    {
        _searchService.Dispose();
        _provider.Dispose();
        _connection.Dispose();
        foreach (var dir in _tempDirs.Where(Directory.Exists))
        {
            Directory.Delete(dir, true);
        }
    }

    private RetroScanService CreateService()
        => new(
            new RetroAgentRegistry(), _provider.GetRequiredService<IServiceScopeFactory>(),
            _mediaPool, _bus, _searchService, new RetroFormatsSettings(), new MediaScanSettings(),
            NullLogger<RetroScanService>.Instance);

    private MediaPool PoolWithDirectory(string name = "Retro")
    {
        var dir = Path.Combine(Path.GetTempPath(), $"aurena-retro-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        _tempDirs.Add(dir);
        return new MediaPool
        {
            Id = MediaPoolId.Generate(),
            Name = name,
            RootPath = dir
        };
    }

    private RetroContext NewContext()
        => _provider.GetRequiredService<IServiceScopeFactory>().CreateScope()
            .ServiceProvider.GetRequiredService<RetroContext>();

    private static async Task<List<T>> CollectAsync<T>(IAsyncEnumerable<T> source)
    {
        var items = new List<T>();
        await foreach (var item in source)
        {
            items.Add(item);
        }

        return items;
    }

    private async Task SeedAsync(params object[] entities)
    {
        await using var context = NewContext();
        foreach (var entity in entities)
        {
            context.Add(entity);
        }

        await context.SaveChangesAsync();
    }

    // ── StreamCollectionSummariesAsync ───────────────────────────────────────────

    [Fact]
    public async Task StreamCollectionSummaries_ReturnsTrackCounts_OrderedByName()
    {
        // Arrange — two collections with differing track counts, seeded out of name order.
        var zeta = new RetroCollection
        {
            Name = "Zeta"
        };
        zeta.Tracks.Add(new RetroTrack("z1.mod")
        {
            Name = "Z1",
            Index = 1
        });
        zeta.Tracks.Add(new RetroTrack("z2.mod")
        {
            Name = "Z2",
            Index = 2
        });
        var alpha = new RetroCollection
        {
            Name = "Alpha"
        };
        alpha.Tracks.Add(new RetroTrack("a1.mod")
        {
            Name = "A1",
            Index = 1
        });
        await SeedAsync(zeta, alpha);

        // Act
        var summaries = await CollectAsync(CreateService().StreamCollectionSummariesAsync(0));

        // Assert — ordered by name, count carried without loading any track entity.
        Assert.Equal(["Alpha", "Zeta"], summaries.Select(s => s.Name));
        Assert.Equal([1, 2], summaries.Select(s => s.TrackCount));
    }

    [Fact]
    public async Task StreamCollectionSummaries_MinDuration_CountsOnlyQualifyingSubsongs()
    {
        // Arrange — a long, a short, and an unknown-duration subsong (unknown is kept like the open path).
        var collection = new RetroCollection
        {
            Name = "Tunes"
        };
        collection.Tracks.Add(new RetroTrack("long.mod")
        {
            Name = "Long",
            Index = 1,
            Duration = TimeSpan.FromSeconds(120)
        });
        collection.Tracks.Add(new RetroTrack("short.mod")
        {
            Name = "Short",
            Index = 2,
            Duration = TimeSpan.FromSeconds(5)
        });
        collection.Tracks.Add(new RetroTrack("unknown.mod")
        {
            Name = "Unknown",
            Index = 3,
            Duration = TimeSpan.Zero
        });
        await SeedAsync(collection);

        // Act — count subsongs of at least 30s (zero/unknown duration counts).
        var summaries = await CollectAsync(CreateService().StreamCollectionSummariesAsync(30));

        // Assert — long + unknown qualify, short is excluded.
        Assert.Equal(2, summaries.Single().TrackCount);
    }

    // ── LoadCollectionWithTracksAsync ────────────────────────────────────────────

    [Fact]
    public async Task LoadCollectionWithTracks_ResolvesPaths_OrdersTracks()
    {
        // Arrange
        var pool = PoolWithDirectory();
        var collection = new RetroCollection
        {
            Name = "Demos",
            MediaPoolId = pool.Id
        };
        collection.Tracks.Add(new RetroTrack("b.mod")
        {
            Name = "B",
            Index = 2,
            SubsongIndex = 0,
            MediaPoolId = pool.Id
        });
        collection.Tracks.Add(new RetroTrack("a.mod")
        {
            Name = "A",
            Index = 1,
            SubsongIndex = 0,
            MediaPoolId = pool.Id
        });
        await SeedAsync(collection);

        // Act
        var loaded = await CreateService().LoadCollectionWithTracksAsync(
            collection.Id, new Dictionary<MediaPoolId, MediaPool>
            {
                [pool.Id] = pool
            });

        // Assert — ordered by index, paths resolved to absolute.
        Assert.NotNull(loaded);
        Assert.Equal(["A", "B"], loaded!.Tracks.Select(t => t.Name));
        Assert.Equal(Path.Combine(pool.RootPath, "a.mod"), loaded.Tracks[0].FilePath);
    }

    [Fact]
    public async Task LoadCollectionWithTracks_UnknownId_ReturnsNull()
    {
        var loaded = await CreateService().LoadCollectionWithTracksAsync(
            RetroCollectionId.Generate(), new Dictionary<MediaPoolId, MediaPool>());

        Assert.Null(loaded);
    }

    [Fact]
    public async Task LoadCollectionWithTracks_MinDuration_FiltersShortSubsongs_ButKeepsUnknown()
    {
        // Arrange
        var collection = new RetroCollection
        {
            Name = "Tunes"
        };
        collection.Tracks.Add(new RetroTrack("long.mod")
        {
            Name = "Long",
            Index = 1,
            Duration = TimeSpan.FromSeconds(120)
        });
        collection.Tracks.Add(new RetroTrack("short.mod")
        {
            Name = "Short",
            Index = 2,
            Duration = TimeSpan.FromSeconds(5)
        });
        collection.Tracks.Add(new RetroTrack("unknown.mod")
        {
            Name = "Unknown",
            Index = 3,
            Duration = TimeSpan.Zero
        });
        await SeedAsync(collection);

        // Act
        var loaded = await CreateService().LoadCollectionWithTracksAsync(
            collection.Id, new Dictionary<MediaPoolId, MediaPool>(), 30);

        // Assert
        Assert.Equal(["Long", "Unknown"], loaded!.Tracks.Select(t => t.Name));
    }

    // ── Begin/Complete scan: orphan reconciliation ───────────────────────────────
    // The scan coordinator owns the directory walk; here we exercise the service's own lifecycle
    // (BeginScanAsync loads the caches and the scanned-pool set, CompleteScanAsync prunes and saves)
    // with no retro files on disk, so reconciliation runs with nothing freshly scanned.

    private static async Task ReconcileAsync(RetroScanService service, params MediaPoolId[] scannedPoolIds)
    {
        await using var session = await service.BeginScanAsync(
            scannedPoolIds, _ => Task.CompletedTask, () => { }, CancellationToken.None);
        await session.CompleteScanAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Scan_RemovesTrack_WhoseFileNoLongerExists()
    {
        // Arrange — a track in a scanned pool whose backing file is gone.
        var pool = PoolWithDirectory();
        var collection = new RetroCollection
        {
            Name = "C",
            DirectoryPath = "",
            MediaPoolId = pool.Id
        };
        collection.Tracks.Add(new RetroTrack("missing.mod")
        {
            Name = "Gone",
            Index = 1,
            MediaPoolId = pool.Id
        });
        await SeedAsync(collection);
        _mediaPool.GetAllAsync().Returns([pool]);

        // Act
        await ReconcileAsync(CreateService(), pool.Id);

        // Assert
        await using var verify = NewContext();
        Assert.Empty(verify.Tracks);
    }

    [Fact]
    public async Task Scan_RemovesEverySubsong_OfAModuleWhoseFileIsGone()
    {
        // Arrange — one module (file) with several subsongs, all sharing the one missing path. The prune
        // groups by file and stats each path once, so every subsong of a gone module must still be removed.
        var pool = PoolWithDirectory();
        var collection = new RetroCollection
        {
            Name = "C",
            DirectoryPath = "",
            MediaPoolId = pool.Id
        };
        for (var i = 0; i < 3; i++)
        {
            collection.Tracks.Add(new RetroTrack("gone.sid")
            {
                Name = $"Subsong {i}",
                Index = i,
                SubsongIndex = i,
                MediaPoolId = pool.Id
            });
        }

        await SeedAsync(collection);
        _mediaPool.GetAllAsync().Returns([pool]);

        // Act
        await ReconcileAsync(CreateService(), pool.Id);

        // Assert — the whole module is pruned, not just its first subsong.
        await using var verify = NewContext();
        Assert.Empty(verify.Tracks);
    }

    [Fact]
    public async Task Scan_SurfacesAWarningRow_ForAFileNoPlayerCanRead()
    {
        // A file with a scannable extension but content no agent recognises produced only a log warning and
        // silently no track — the user saw nothing. It must now surface as a Warning found-list row instead.
        var pool = PoolWithDirectory();
        _mediaPool.GetAllAsync().Returns([pool]);
        var bogus = Path.Combine(pool.RootPath, "GREG - Odyssey.mod");
        await File.WriteAllBytesAsync(bogus, new byte[16]);

        var service = CreateService();
        await using var session = await service.BeginScanAsync(
            [pool.Id], _ => Task.CompletedTask, () => { }, CancellationToken.None);
        await session.ConsumeAsync(
            new ScanUnit(pool, pool.RootPath, [bogus]), new Progress<int>(), CancellationToken.None);

        var warned = _bus.Published.OfType<MediaScanItemFoundEvent>()
            .SingleOrDefault(e => e.Status == MediaScanItemStatus.Warning);
        Assert.NotNull(warned);
        Assert.Equal("GREG - Odyssey.mod", warned!.Name);
        Assert.Equal(pool.Id, warned.PoolId);
        Assert.Equal(MediaLibraryIds.RetroMediaLibraryId, warned.Source);
        // No track was created for the unreadable file.
        await using var verify = NewContext();
        Assert.Empty(verify.Tracks);
    }

    [Fact]
    public async Task Scan_KeepsEverySubsong_OfAModuleWhoseFileStillExists()
    {
        // Arrange — a module with several subsongs sharing one file that IS present on disk. None may be
        // pruned; the shared existence check must resolve to "exists" for all of them.
        var pool = PoolWithDirectory();
        await File.WriteAllTextAsync(Path.Combine(pool.RootPath, "present.sid"), "PSID");
        var collection = new RetroCollection
        {
            Name = "C",
            DirectoryPath = "",
            MediaPoolId = pool.Id
        };
        for (var i = 0; i < 3; i++)
        {
            collection.Tracks.Add(new RetroTrack("present.sid")
            {
                Name = $"Subsong {i}",
                Index = i,
                SubsongIndex = i,
                MediaPoolId = pool.Id
            });
        }

        await SeedAsync(collection);
        _mediaPool.GetAllAsync().Returns([pool]);

        // Act
        await ReconcileAsync(CreateService(), pool.Id);

        // Assert — every subsong survives.
        await using var verify = NewContext();
        Assert.Equal(3, verify.Tracks.Count());
    }

    [Fact]
    public async Task Scan_KeepsTrack_WhosePoolWasRemovedFromConfig()
    {
        // Arrange — a track whose pool id is not among the current pools (the pool was removed, perhaps
        // by mistake). A config edit must not delete a library, so the track is kept; it simply can't be
        // resolved to a path until the pool returns.
        var scannedPool = PoolWithDirectory();
        var orphanPoolId = MediaPoolId.Generate();
        var collection = new RetroCollection
        {
            Name = "C",
            MediaPoolId = orphanPoolId
        };
        collection.Tracks.Add(new RetroTrack("x.mod")
        {
            Name = "Orphan",
            Index = 1,
            MediaPoolId = orphanPoolId
        });
        await SeedAsync(collection);
        _mediaPool.GetAllAsync().Returns([scannedPool]);

        // Act
        await ReconcileAsync(CreateService(), scannedPool.Id);

        // Assert — the track (and its collection) survive untouched.
        await using var verify = NewContext();
        Assert.Single(verify.Tracks);
        Assert.Single(verify.Collections);
    }

    [Fact]
    public async Task Scan_RemovesCollection_InScannedPoolThatWasNotTouched()
    {
        // Arrange — an empty scanned pool means its stale collection is no longer present on disk.
        var pool = PoolWithDirectory();
        await SeedAsync(new RetroCollection
        {
            Name = "Stale",
            DirectoryPath = "old",
            MediaPoolId = pool.Id
        });
        _mediaPool.GetAllAsync().Returns([pool]);

        // Act
        await ReconcileAsync(CreateService(), pool.Id);

        // Assert
        await using var verify = NewContext();
        Assert.Empty(verify.Collections);
    }

    [Fact]
    public async Task Scan_KeepsCollection_InAPoolThatWasNotScanned()
    {
        // Arrange — a collection in a pool that isn't part of this scan must be left alone.
        var scannedPool = PoolWithDirectory();
        var otherPoolId = MediaPoolId.Generate();
        await SeedAsync(new RetroCollection
        {
            Name = "Keep",
            MediaPoolId = otherPoolId
        });
        _mediaPool.GetAllAsync().Returns([scannedPool]);

        // Act
        await ReconcileAsync(CreateService(), scannedPool.Id);

        // Assert — only collections in a scanned pool are reconciled, so this one survives.
        await using var verify = NewContext();
        Assert.Single(verify.Collections);
    }

    [Fact]
    public async Task Scan_KeepsCollection_InAConfiguredPoolThatWasNotSelectedForThisScan()
    {
        // Arrange — two configured pools that BOTH exist on disk and are both returned by the pool
        // service. A collection lives in the second, but only the first is selected for this scan. This
        // is the regression for the data-loss bug: scanning a single pool pruned every other pool's
        // collections as "scanned but untouched", silently wiping the library.
        var selectedPool = PoolWithDirectory("Selected");
        var unselectedPool = PoolWithDirectory("Unselected");
        await SeedAsync(new RetroCollection
        {
            Name = "Keep",
            MediaPoolId = unselectedPool.Id
        });
        _mediaPool.GetAllAsync().Returns([selectedPool, unselectedPool]);

        // Act — scan only the selected pool.
        await ReconcileAsync(CreateService(), selectedPool.Id);

        // Assert — the unselected pool's collection is untouched.
        await using var verify = NewContext();
        Assert.Single(verify.Collections);
    }

    [Fact]
    public async Task Scan_PruningACollection_AlsoRemovesItFromTheSearchIndex()
    {
        // Arrange — a collection present in both the DB and the search index, in a scanned pool that is
        // now empty on disk so the scan prunes it. The index must drop it too: the build only adds, so
        // otherwise it keeps matching searches that no longer hydrate (the "ghost" the incident surfaced).
        var pool = PoolWithDirectory();
        var collection = new RetroCollection
        {
            Name = "Ghostbusters",
            DirectoryPath = "old",
            MediaPoolId = pool.Id
        };
        collection.Tracks.Add(new RetroTrack("old/theme.mod")
        {
            Name = "Theme",
            Index = 1,
            MediaPoolId = pool.Id
        });
        await SeedAsync(collection);
        _searchService.IndexCollection(collection);
        _mediaPool.GetAllAsync().Returns([pool]);

        // Precondition — the index returns it before the prune.
        Assert.Contains(collection.Id, _searchService.SearchCollections("Ghostbusters"));

        // Act
        await ReconcileAsync(CreateService(), pool.Id);

        // Assert — gone from the DB and from the index.
        await using var verify = NewContext();
        Assert.Empty(verify.Collections);
        Assert.Empty(_searchService.SearchCollections("Ghostbusters"));
        Assert.Empty(_searchService.GetIndexedCollectionIds([collection.Id]));
    }

    [Fact]
    public async Task Scan_KeepsTracksAndCollection_WhenPoolRootIsUnmounted()
    {
        // Arrange — a pool that is still configured but whose root is absent this scan (unmounted share,
        // ejected drive). File.Exists would report every file gone, but the library must NOT be wiped.
        var pool = new MediaPool
        {
            Id = MediaPoolId.Generate(),
            Name = "Unmounted",
            RootPath = Path.Combine(Path.GetTempPath(), $"aurena-missing-{Guid.NewGuid():N}")
        };
        var collection = new RetroCollection
        {
            Name = "C",
            DirectoryPath = "tunes",
            MediaPoolId = pool.Id
        };
        collection.Tracks.Add(new RetroTrack("tunes/song.mod")
        {
            Name = "Song",
            Index = 1,
            MediaPoolId = pool.Id
        });
        await SeedAsync(collection);
        _mediaPool.GetAllAsync().Returns([pool]);

        // Act
        await ReconcileAsync(CreateService(), pool.Id);

        // Assert — both the track and its collection survive untouched.
        await using var verify = NewContext();
        Assert.Single(verify.Tracks);
        Assert.Single(verify.Collections);
    }

    [Fact]
    public async Task Scan_VisitsEveryFileExactlyOnce_AndKeepsThemInOrder()
    {
        // The walk reads files ahead of itself on several threads and drains that window in order. A window
        // that loses its tail, double-drains, or gives up ordering would be invisible in a one-file test, so
        // scan a run of files long enough to fill and refill it and assert both properties at once. Each file
        // is unreadable, so each surfaces as exactly one Warning row named after it — an order-preserving
        // per-file receipt.
        var pool = PoolWithDirectory();
        _mediaPool.GetAllAsync().Returns([pool]);

        var files = new List<string>();
        for (var i = 0; i < 40; i++)
        {
            var path = Path.Combine(pool.RootPath, $"tune-{i:D2}.mod");
            await File.WriteAllBytesAsync(path, new byte[16]);
            files.Add(path);
        }

        var service = CreateService();
        await using var session = await service.BeginScanAsync(
            [pool.Id], _ => Task.CompletedTask, () => { }, CancellationToken.None);
        await session.ConsumeAsync(
            new ScanUnit(pool, pool.RootPath, files), new Progress<int>(), CancellationToken.None);

        var warned = _bus.Published.OfType<MediaScanItemFoundEvent>()
            .Where(e => e.Status == MediaScanItemStatus.Warning)
            .Select(e => e.Name)
            .ToList();

        Assert.Equal(files.Select(Path.GetFileName), warned);
    }

    [Fact]
    public async Task Scan_ReportsProgressOncePerFile_EvenWhenOneResolvesOutsideThePool()
    {
        // A path outside the pool root is read as "nothing to stage" and yields no parse at all — the one
        // case the drain loop handles with no work to apply. It must still advance progress and leave the
        // files around it untouched, so a stray path can never desynchronise the scan's progress bar.
        var pool = PoolWithDirectory();
        var outsider = PoolWithDirectory("Elsewhere");
        _mediaPool.GetAllAsync().Returns([pool]);

        var inside = Path.Combine(pool.RootPath, "inside.mod");
        var strayPath = Path.Combine(outsider.RootPath, "stray.mod");
        var alsoInside = Path.Combine(pool.RootPath, "also-inside.mod");
        foreach (var path in (string[])[inside, strayPath, alsoInside])
        {
            await File.WriteAllBytesAsync(path, new byte[16]);
        }

        // Not Progress<int>: it posts its callback to the thread pool, so the count could still be in flight
        // when this test reads it. The walk reports on its own lane, so record there.
        var reported = new CountingProgress();
        var service = CreateService();
        await using var session = await service.BeginScanAsync(
            [pool.Id], _ => Task.CompletedTask, () => { }, CancellationToken.None);
        await session.ConsumeAsync(
            new ScanUnit(pool, pool.RootPath, [inside, strayPath, alsoInside]),
            reported, CancellationToken.None);

        var warned = _bus.Published.OfType<MediaScanItemFoundEvent>()
            .Where(e => e.Status == MediaScanItemStatus.Warning)
            .Select(e => e.Name)
            .ToList();

        // Both in-pool files warned, in order; the stray one produced nothing.
        Assert.Equal(["inside.mod", "also-inside.mod"], warned);
        Assert.Equal(3, reported.Total);
    }

    [Fact]
    public void ParseConcurrency_FollowsTheUsersMediaScanSetting()
    {
        // The walk's read-ahead width is the user's Media Scan concurrency setting, not a private constant —
        // so turning the setting down genuinely leaves the machine free during a sweep.
        var settings = new MediaScanSettings
        {
            ConcurrencyMode = MediaScanConcurrencyMode.Manual,
            ManualConcurrency = 3
        };

        var service = new RetroScanService(
            new RetroAgentRegistry(), _provider.GetRequiredService<IServiceScopeFactory>(),
            _mediaPool, _bus, _searchService, new RetroFormatsSettings(), settings,
            NullLogger<RetroScanService>.Instance);

        Assert.Equal(MediaScanConcurrency.Resolve(settings), service.MaxParseConcurrency);
        Assert.Equal(3, service.MaxParseConcurrency);
    }

    // Records progress synchronously on the reporting thread. Progress<T> would hand the callback to the
    // thread pool, leaving a test free to assert before the count lands.
    private sealed class CountingProgress : IProgress<int>
    {
        private int _total;

        public int Total => Volatile.Read(ref _total);

        public void Report(int value) => Interlocked.Add(ref _total, value);
    }
}
