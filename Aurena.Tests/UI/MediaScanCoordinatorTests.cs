// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.UI;
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;
using NSubstitute;

namespace Aurena.Tests.UI;

// The scan coordinator walks every media pool's directory tree once and dispatches each directory to
// the consumers that claim files in it — ByDirectory consumers get one call per directory, ByFile one
// per file. These tests drive it over a real temp pool tree with fake consumers and assert the
// dispatch, the aggregate total/progress events, and the begin/complete bracketing.
public sealed class MediaScanCoordinatorTests : IDisposable
{
    private readonly SyncBus _bus = new();
    private readonly IMediaPoolService _mediaPool = Substitute.For<IMediaPoolService>();
    private readonly FakePoolStorage _storage = new();
    private readonly List<string> _tempDirs = [];

    public void Dispose()
    {
        foreach (var dir in _tempDirs.Where(Directory.Exists))
        {
            Directory.Delete(dir, true);
        }
    }

    private MediaPool PoolWith(params (string RelativeDir, string FileName)[] files)
    {
        var root = Path.Combine(Path.GetTempPath(), $"aurena-coord-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        _tempDirs.Add(root);
        foreach (var (relativeDir, fileName) in files)
        {
            var dir = Path.Combine(root, relativeDir);
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, fileName), "x");
        }

        return new MediaPool
        {
            Id = MediaPoolId.Generate(),
            Name = "Pool",
            RootPath = root
        };
    }

    private MediaScanCoordinator CreateCoordinator(params IMediaScanConsumer[] consumers)
        => new(consumers, _mediaPool, _storage, _bus);

    private MediaScanCoordinator CreateCoordinator(Func<DateTime> clock, params IMediaScanConsumer[] consumers)
        => new(consumers, _mediaPool, _storage, _bus, clock);

    [Fact]
    public async Task DispatchesEachFile_ToTheConsumerWhoseExtensionClaimsIt()
    {
        // Arrange — one pool holding a .flac (album) and a .mod (retro) in different directories.
        var pool = PoolWith(("Album", "track.flac"), ("Retro", "tune.mod"));
        _mediaPool.GetAllAsync().Returns([pool]);

        var album = new FakeConsumer(MediaLibraryIds.AlbumMediaLibraryId, ScanMode.ByDirectory, "flac");
        var retro = new FakeConsumer(MediaLibraryIds.RetroMediaLibraryId, ScanMode.ByFile, "mod");

        // Act
        await CreateCoordinator(album, retro).ScanAsync();

        // Assert — each consumer only ever saw its own file.
        Assert.Equal(["track.flac"], album.ConsumedFiles.Select(Path.GetFileName));
        Assert.Equal(["tune.mod"], retro.ConsumedFiles.Select(Path.GetFileName));
    }

    [Fact]
    public async Task OsSidecarFiles_AreNeitherClaimedNorCounted_EvenSharingAMediaExtension()
    {
        // Arrange — a macOS AppleDouble sidecar ("._tune.ay", written beside every file on a non-HFS
        // volume) sits next to the real module and carries the same extension, plus a Finder .DS_Store.
        // An extension-only claim hands the scanner a metadata blob no agent can read, and each one
        // surfaces as a spurious "No player for this format" warning row.
        var pool = PoolWith(("Retro", "tune.ay"), ("Retro", "._tune.ay"), ("Retro", ".DS_Store"));
        _mediaPool.GetAllAsync().Returns([pool]);
        var retro = new FakeConsumer(MediaLibraryIds.RetroMediaLibraryId, ScanMode.ByFile, "ay");

        // Act
        await CreateCoordinator(retro).ScanAsync();

        // Assert — only the real module reaches the consumer, and the count pass agrees (a file counted
        // but never walked would leave progress short of 100%).
        Assert.Equal(["tune.ay"], retro.ConsumedFiles.Select(Path.GetFileName));
        Assert.Equal(1, _bus.Published.OfType<MediaScanStartedEvent>().Single().Total);
    }

    [Fact]
    public async Task Scan_StampsEachWalkedPoolsLastScannedTime()
    {
        // Arrange — two pools, both walked this run.
        var first = PoolWith(("Album", "a.flac"));
        var second = PoolWith(("Album", "b.flac"));
        _mediaPool.GetAllAsync().Returns([first, second]);
        var album = new FakeConsumer(MediaLibraryIds.AlbumMediaLibraryId, ScanMode.ByDirectory, "flac");
        var now = new DateTime(2026, 3, 1, 9, 30, 0, DateTimeKind.Utc);

        // Act
        await CreateCoordinator(() => now, album).ScanAsync();

        // Assert — the coordinator records when the pools it walked were last scanned, in one batched write
        // carrying both pool ids and the run's time.
        await _mediaPool.Received(1).SetLastScannedAsync(
            Arg.Is<IReadOnlyCollection<MediaPoolId>>(ids =>
                ids.Count == 2 && ids.Contains(first.Id) && ids.Contains(second.Id)),
            now);
    }

    [Fact]
    public async Task Scan_DoesNotStampAPoolItNeverWalked()
    {
        // Arrange — two configured pools; only the first is selected. The unselected pool was never walked, so
        // its last-scanned time must be left untouched.
        var selected = PoolWith(("Album", "a.flac"));
        var other = PoolWith(("Album", "b.flac"));
        _mediaPool.GetAllAsync().Returns([selected, other]);
        var album = new FakeConsumer(MediaLibraryIds.AlbumMediaLibraryId, ScanMode.ByDirectory, "flac");

        // Act — scan only the selected pool.
        await CreateCoordinator(album).ScanAsync([selected.Id]);

        // Assert — only the selected pool is stamped.
        await _mediaPool.Received(1).SetLastScannedAsync(
            Arg.Is<IReadOnlyCollection<MediaPoolId>>(ids => ids.Count == 1 && ids.Contains(selected.Id)),
            Arg.Any<DateTime>());
    }

    [Fact]
    public async Task PartialScan_ScopesConsumersToSelectedPoolsOnly()
    {
        // Arrange — two configured pools that both exist; only the first is selected to scan. A consumer
        // must be told to scope its orphan pruning to the selection, or the unselected pool's library is
        // silently wiped (the data-loss bug this guards).
        var selected = PoolWith(("Album", "a.flac"));
        var other = PoolWith(("Album", "b.flac"));
        _mediaPool.GetAllAsync().Returns([selected, other]);
        var album = new FakeConsumer(MediaLibraryIds.AlbumMediaLibraryId, ScanMode.ByDirectory, "flac");

        // Act — scan only the selected pool.
        await CreateCoordinator(album).ScanAsync([selected.Id]);

        // Assert — the consumer saw only the selected pool, both as walked files and as its prune scope.
        Assert.Equal(["a.flac"], album.ConsumedFiles.Select(Path.GetFileName));
        Assert.Equal([selected.Id], album.ReceivedScannedPoolIds);
    }

    [Fact]
    public async Task ByDirectory_GetsOneCallPerDirectory_ByFile_OnePerFile()
    {
        // Arrange — one directory with two album files and two retro files.
        var pool = PoolWith(
            ("Mixed", "a.flac"), ("Mixed", "b.flac"),
            ("Mixed", "x.mod"), ("Mixed", "y.mod"));
        _mediaPool.GetAllAsync().Returns([pool]);

        var album = new FakeConsumer(MediaLibraryIds.AlbumMediaLibraryId, ScanMode.ByDirectory, "flac");
        var retro = new FakeConsumer(MediaLibraryIds.RetroMediaLibraryId, ScanMode.ByFile, "mod");

        // Act
        await CreateCoordinator(album, retro).ScanAsync();

        // Assert — album: one ConsumeAsync carrying both files; retro: one per file.
        Assert.Equal(1, album.ConsumeCalls);
        Assert.Equal(2, album.ConsumedFiles.Count);
        Assert.Equal(2, retro.ConsumeCalls);
    }

    [Fact]
    public async Task PublishesAggregateTotal_AndOneProgressTickPerProcessedFile()
    {
        // Arrange — three claimed files across the pool (a fourth is unclaimed and ignored).
        var pool = PoolWith(("D", "a.flac"), ("D", "b.flac"), ("D", "c.mod"), ("D", "notes.txt"));
        _mediaPool.GetAllAsync().Returns([pool]);

        var album = new FakeConsumer(MediaLibraryIds.AlbumMediaLibraryId, ScanMode.ByDirectory, "flac");
        var retro = new FakeConsumer(MediaLibraryIds.RetroMediaLibraryId, ScanMode.ByFile, "mod");

        // Act
        await CreateCoordinator(album, retro).ScanAsync();

        // Assert — total counts only claimed files; one progress event per file the consumers ticked.
        Assert.Equal(3, _bus.Published.OfType<MediaScanStartedEvent>().Single().Total);
        Assert.Equal(3, _bus.Published.OfType<MediaScanProgressEvent>().Count());
    }

    [Fact]
    public async Task ExcludedDirectory_IsSkippedForBothWalkAndTotal_IncludingItsSubtree()
    {
        // Arrange — a normal album directory plus a "Downloads" subtree carrying the scan-exclusion marker.
        // The marker opts that folder (and everything beneath it) out of the scan, so a plugin that stashes
        // non-library files inside a pool (podcast episodes, say) never has them turned into spurious items.
        var pool = PoolWith(("Album", "track.flac"), ("Downloads/Feed", "episode.flac"));
        File.WriteAllText(
            Path.Combine(pool.RootPath, "Downloads", MediaScanExclusion.MarkerFileName), "");
        _mediaPool.GetAllAsync().Returns([pool]);

        var album = new FakeConsumer(MediaLibraryIds.AlbumMediaLibraryId, ScanMode.ByDirectory, "flac");

        // Act
        await CreateCoordinator(album).ScanAsync();

        // Assert — only the album file was dispatched, and the total counted only it (the marker sat in an
        // ancestor of episode.flac, proving the whole subtree is pruned, not just the marked directory).
        Assert.Equal(["track.flac"], album.ConsumedFiles.Select(Path.GetFileName));
        Assert.Equal(1, _bus.Published.OfType<MediaScanStartedEvent>().Single().Total);
    }

    [Fact]
    public async Task PublishesAPoolStartedEvent_PerPool_InWalkOrder()
    {
        // Arrange — two pools; the walk visits them in turn, announcing each as it starts so the Scan hub
        // can show which pool is active.
        var first = PoolWith(("D", "a.flac"));
        var second = PoolWith(("D", "b.flac"));
        _mediaPool.GetAllAsync().Returns([first, second]);
        var album = new FakeConsumer(MediaLibraryIds.AlbumMediaLibraryId, ScanMode.ByDirectory, "flac");

        // Act
        await CreateCoordinator(album).ScanAsync();

        // Assert — one per pool, in the order they were walked.
        Assert.Equal(
            [first.Id, second.Id],
            _bus.Published.OfType<MediaScanPoolStartedEvent>().Select(e => e.PoolId));
    }

    [Fact]
    public async Task BracketsTheWalk_WithBeginAndComplete()
    {
        // Arrange
        var pool = PoolWith(("D", "a.flac"));
        _mediaPool.GetAllAsync().Returns([pool]);
        var album = new FakeConsumer(MediaLibraryIds.AlbumMediaLibraryId, ScanMode.ByDirectory, "flac");

        // Act
        await CreateCoordinator(album).ScanAsync();

        // Assert — Begin ran before any Consume, Complete ran after, and the session was disposed last
        // (the coordinator owns the session's lifetime, so the scope is always released).
        Assert.True(album.BeganBeforeFirstConsume);
        Assert.True(album.Completed);
        Assert.True(album.Disposed);
        Assert.True(album.DisposedAfterComplete);
    }

    [Fact]
    public async Task OfflineNetworkPool_IsPreservedAndItsScanDeferred_NotErrored()
    {
        // Arrange — two pools that both exist on disk, but one's storage reports Offline (a network share
        // that's off the LAN right now). The old Directory.Exists filter would have walked it; reachability
        // must instead defer its scan without treating it as an error, since its data is intact.
        var online = PoolWith(("Album", "a.flac"));
        var offline = PoolWith(("Album", "b.flac"));
        _storage.Reachability[offline.RootPath] = PoolReachability.Offline;
        _mediaPool.GetAllAsync().Returns([online, offline]);
        var album = new FakeConsumer(MediaLibraryIds.AlbumMediaLibraryId, ScanMode.ByDirectory, "flac");

        // Act
        var errors = await CreateCoordinator(album).ScanAsync();

        // Assert — only the online pool was walked, counted and announced; the offline pool is silently
        // preserved for a later scan (no error), not dropped as broken.
        Assert.Equal(["a.flac"], album.ConsumedFiles.Select(Path.GetFileName));
        Assert.Empty(errors);
        Assert.Equal([online.Id], _bus.Published.OfType<MediaScanPoolStartedEvent>().Select(e => e.PoolId));
        Assert.Equal(1, _bus.Published.OfType<MediaScanStartedEvent>().Single().Total);
    }

    [Fact]
    public async Task InvalidLocalPool_SurfacesAnError_AndIsNotScanned()
    {
        // Arrange — two pools that both exist on disk, but one's storage reports Invalid (a Local Folder
        // whose directory is genuinely gone — not merely offline). This is the one true error state and must
        // be surfaced rather than silently dropped the way the old filter did.
        var valid = PoolWith(("Album", "a.flac"));
        var invalid = PoolWith(("Album", "b.flac"));
        _storage.Reachability[invalid.RootPath] = PoolReachability.Invalid;
        _mediaPool.GetAllAsync().Returns([valid, invalid]);
        var album = new FakeConsumer(MediaLibraryIds.AlbumMediaLibraryId, ScanMode.ByDirectory, "flac");

        // Act
        var errors = await CreateCoordinator(album).ScanAsync();

        // Assert — the invalid pool produced a single error naming its location and was not scanned, while
        // the valid pool scanned normally.
        Assert.Equal(["a.flac"], album.ConsumedFiles.Select(Path.GetFileName));
        var error = Assert.Single(errors);
        Assert.Contains(invalid.RootPath, error);
    }

    [Fact]
    public async Task NoPools_PublishesZeroTotal_AndConsumesNothing()
    {
        // Arrange — no accessible pools.
        _mediaPool.GetAllAsync().Returns([]);
        var album = new FakeConsumer(MediaLibraryIds.AlbumMediaLibraryId, ScanMode.ByDirectory, "flac");

        // Act
        var errors = await CreateCoordinator(album).ScanAsync();

        // Assert — a clean, empty run: zero total, nothing consumed.
        Assert.Empty(errors);
        Assert.Equal(0, _bus.Published.OfType<MediaScanStartedEvent>().Single().Total);
        Assert.Equal(0, album.ConsumeCalls);
    }

    [Fact]
    public async Task UnreadablePoolRoot_IsRecordedOnce_AndDoesNotAbortOtherPools()
    {
        // POSIX permission bits drive this simulation of a protected folder (e.g. the macOS Music
        // library); Windows ACLs behave differently, so skip there.
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        // Arrange — a readable pool with a claimed file, plus one whose root we lock so both the count
        // pass and the walk hit "access denied". The blocked pool is listed first to prove it doesn't
        // abort the run before the readable pool is reached.
        var blocked = PoolWith(("D", "hidden.flac"));
        var readable = PoolWith(("D", "a.flac"));
        File.SetUnixFileMode(blocked.RootPath, UnixFileMode.None);
        _mediaPool.GetAllAsync().Returns([blocked, readable]);

        var album = new FakeConsumer(MediaLibraryIds.AlbumMediaLibraryId, ScanMode.ByDirectory, "flac");

        try
        {
            // Act
            var errors = await CreateCoordinator(album).ScanAsync();

            // Assert — the blocked root is reported exactly once (the count pass and the walk both hit
            // it, de-duped to a single line), and the readable pool was still fully scanned.
            Assert.Single(errors);
            Assert.Contains(blocked.RootPath, errors[0]);
            Assert.Equal(["a.flac"], album.ConsumedFiles.Select(Path.GetFileName));
        }
        finally
        {
            // Restore access so the temp tree can be deleted in Dispose.
            File.SetUnixFileMode(blocked.RootPath,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public async Task ScanAsync_WhileAlreadyScanning_IsRejectedSynchronously()
    {
        // Arrange — hold the first scan in-flight by gating the pool fetch it runs on, so a second
        // call arrives while the first is still scanning.
        var poolFetchGate = new TaskCompletionSource<IReadOnlyList<MediaPool>>();
        _mediaPool.GetAllAsync().Returns(poolFetchGate.Task);
        var album = new FakeConsumer(MediaLibraryIds.AlbumMediaLibraryId, ScanMode.ByDirectory, "flac");
        var coordinator = CreateCoordinator(album);

        // Act — start one scan, wait until it is genuinely running, then attempt a second.
        var first = coordinator.ScanAsync();
        await WaitUntilAsync(() => coordinator.IsScanning);
        var second = coordinator.ScanAsync();

        // Assert — the re-entrant call short-circuited synchronously (the atomic start gate rejected it
        // before any await) rather than starting a second walk on the same gated pool fetch.
        Assert.True(second.IsCompleted);
        Assert.Empty(await second);
        Assert.True(coordinator.IsScanning);
        Assert.Equal(0, album.ConsumeCalls);

        // Cleanup — release the first scan and let it finish.
        poolFetchGate.SetResult([]);
        await first;
    }

    [Fact]
    public async Task Cancel_DuringScanAndAfterItEnds_DoesNotThrow()
    {
        // Arrange — gate the pool fetch so the scan is in-flight when the first Cancel lands, and signal
        // from inside the stub the instant the background walk enters that fetch. IsScanning flips
        // synchronously inside ScanAsync — before Task.Run's delegate is even dequeued — so waiting on it
        // (under a saturated thread pool the delegate sits queued) would let Cancel fire first, cancelling
        // the token before the task starts; Task.Run would then cancel the task outright and `await first`
        // would throw. Waiting until GetAllAsync is actually called proves the walk is genuinely running.
        var enteredFetch = new TaskCompletionSource();
        var poolFetchGate = new TaskCompletionSource<IReadOnlyList<MediaPool>>();
        _mediaPool.GetAllAsync().Returns(_ =>
        {
            enteredFetch.TrySetResult();
            return poolFetchGate.Task;
        });
        var album = new FakeConsumer(MediaLibraryIds.AlbumMediaLibraryId, ScanMode.ByDirectory, "flac");
        var coordinator = CreateCoordinator(album);

        // Act — cancel a live scan (reads the live linked source), let it finish, then cancel again once
        // the source has been disposed and nulled in ScanAsync's finally.
        var first = coordinator.ScanAsync();
        await enteredFetch.Task;
        coordinator.Cancel();
        poolFetchGate.SetResult([]);
        await first;
        coordinator.Cancel();

        // Assert — neither cancel threw (a disposed-source race would surface as ObjectDisposedException),
        // and the coordinator settled back to idle.
        Assert.False(coordinator.IsScanning);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 500 && !condition(); i++)
        {
            await Task.Delay(10);
        }
    }

    // A pool storage whose reachability is scriptable per pool root; roots with no override fall back to the
    // real filesystem check, so the temp-tree tests above keep exercising the ordinary Online path unchanged.
    private sealed class FakePoolStorage : IPoolStorage
    {
        public Dictionary<string, PoolReachability> Reachability { get; } = [];

        public PoolReachability ProbeReachability(MediaPool pool)
            => Reachability.TryGetValue(pool.RootPath, out var reachability)
                ? reachability
                : Directory.Exists(pool.RootPath)
                    ? PoolReachability.Online
                    : PoolReachability.Invalid;

        public string[] EnumerateFiles(string directory) => Directory.GetFiles(directory);

        public string[] EnumerateDirectories(string directory) => Directory.GetDirectories(directory);
    }

    // A scriptable consumer that records how the coordinator fed it. It doubles as its own session
    // (BeginScanAsync returns itself) so a single object captures the whole begin → consume → complete →
    // dispose lifecycle the coordinator drives.
    private sealed class FakeConsumer(MediaLibraryId id, ScanMode mode, params string[] extensions)
        : IMediaScanConsumer, IMediaScanSession
    {
        private bool _began;

        public List<string> ConsumedFiles { get; } = [];
        public int ConsumeCalls { get; private set; }
        public bool Completed { get; private set; }
        public bool Disposed { get; private set; }
        public bool DisposedAfterComplete { get; private set; } = true;
        public bool BeganBeforeFirstConsume { get; private set; } = true;

        public IReadOnlyCollection<MediaPoolId> ReceivedScannedPoolIds { get; private set; } = [];

        public MediaLibraryId Id => id;
        public string Label => "Fake";
        public string PluginName => "Fake";
        public IconDescriptor Icon => PackIconPhosphorIconsKind.File;
        public ScanMode Mode => mode;
        public IReadOnlySet<string> FileExtensions { get; } = new HashSet<string>(extensions, StringComparer.OrdinalIgnoreCase);

        public Task<IMediaScanSession> BeginScanAsync(IReadOnlyCollection<MediaPoolId> scannedPoolIds, CancellationToken ct)
        {
            _began = true;
            ReceivedScannedPoolIds = scannedPoolIds;
            return Task.FromResult<IMediaScanSession>(this);
        }

        public Task ConsumeAsync(ScanUnit unit, IProgress<int> progress, CancellationToken ct)
        {
            if (!_began)
            {
                BeganBeforeFirstConsume = false;
            }

            ConsumeCalls++;
            foreach (var file in unit.Files)
            {
                ConsumedFiles.Add(file);
                progress.Report(1);
            }

            return Task.CompletedTask;
        }

        public Task CompleteScanAsync(CancellationToken ct)
        {
            Completed = true;
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            if (!Completed)
            {
                DisposedAfterComplete = false;
            }

            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }
}