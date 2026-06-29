using Album.Plugin.Albums;
using Aurena.Core;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using AlbumEntity = Album.Plugin.Data.Models.Album;
using TrackEntity = Album.Plugin.Data.Models.AlbumTrack;

namespace Album.Plugin.Tests;

// AlbumFolderSyncService moves an album's folder when its artist/title change, and renames track files
// to match their index+title. It is file IO on plain paths, so these tests drive it against a throwaway
// temp directory: the folder copy + progress + cancellation cleanup, the pure ComputeRenames diff, and
// the rename execution (locked-file skip, sidecar move, failure capture).
public sealed class AlbumFolderSyncServiceTests : IDisposable
{
    private readonly IPendingDeletesService _pendingDeletes = Substitute.For<IPendingDeletesService>();
    private readonly string _root;

    public AlbumFolderSyncServiceTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"aurena-foldersync-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    private AlbumFolderSyncService CreateService()
        => new(_pendingDeletes, NullLogger<AlbumFolderSyncService>.Instance);

    private static AlbumEntity Album(MediaPool? pool, string directoryPath, params TrackEntity[] tracks)
    {
        var album = new AlbumEntity("Album", "Artist", 2000)
        {
            DirectoryPath = directoryPath,
            MediaPool = pool
        };
        album.Tracks.AddRange(tracks);
        return album;
    }

    // Creates an audio file under the pool root and returns a matching track (FilePath relative to root).
    private TrackEntity SeedTrack(MediaPool pool, string relativePath, int index, string name)
    {
        var abs = Path.Combine(pool.RootPath, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(abs)!);
        File.WriteAllText(abs, "audio");
        return new TrackEntity(relativePath)
        {
            Name = name,
            Index = index,
            MediaPoolId = pool.Id
        };
    }

    private MediaPool Pool()
        => new()
        {
            Id = MediaPoolId.Generate(),
            Name = "Main",
            RootPath = _root
        };

    // ── SyncFolderAsync: guards ──────────────────────────────────────────────────

    [Fact]
    public async Task SyncFolder_NoMediaPool_ReturnsError()
    {
        // Arrange
        var album = Album(null, "Artist/Album");

        // Act
        var result = await CreateService().SyncFolderAsync(album, "New", "New", new RecordingProgress());

        // Assert
        Assert.False(result.Moved);
        Assert.Contains("no media pool", result.Error);
    }

    [Fact]
    public async Task SyncFolder_OldDirectoryMissing_ReturnsError()
    {
        // Arrange — the album's directory does not exist on disk.
        var album = Album(Pool(), "Missing/Folder");

        // Act
        var result = await CreateService().SyncFolderAsync(album, "New", "New", new RecordingProgress());

        // Assert
        Assert.False(result.Moved);
        Assert.Contains("not found", result.Error);
    }

    // ── SyncFolderAsync: success ─────────────────────────────────────────────────

    [Fact]
    public async Task SyncFolder_CopiesFilesToNewFolder_AndReportsProgress()
    {
        // Arrange
        var pool = Pool();
        var t1 = SeedTrack(pool, "Artist/Album/01.flac", 1, "One");
        var t2 = SeedTrack(pool, "Artist/Album/02.flac", 2, "Two");
        var album = Album(pool, "Artist/Album", t1, t2);
        var progress = new RecordingProgress();

        // Act
        var result = await CreateService().SyncFolderAsync(album, "New Artist", "New Album", progress);

        // Assert
        Assert.True(result.Moved);
        var newDir = Path.Combine(_root, "New Artist", "New Album");
        Assert.Equal(newDir, result.NewDirectory);
        Assert.True(File.Exists(Path.Combine(newDir, "01.flac")));
        Assert.True(File.Exists(Path.Combine(newDir, "02.flac")));
        Assert.Equal(Path.Combine(_root, "Artist", "Album"), result.OldDirectory);
        Assert.Equal(2, progress.Reports.Count); // one report per copied file
        // New relative paths are reported per track, rooted at the new folder.
        Assert.Equal(Path.Combine("New Artist", "New Album", "01.flac"), result.NewRelativePaths![t1.Id]);
    }

    [Fact]
    public async Task SyncFolder_Cancelled_CleansUpPartialCopy_AndThrows()
    {
        // Arrange
        var pool = Pool();
        var track = SeedTrack(pool, "Artist/Album/01.flac", 1, "One");
        var album = Album(pool, "Artist/Album", track);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        // Act / Assert — a cancelled token aborts the copy and removes the half-built destination.
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            CreateService().SyncFolderAsync(album, "New Artist", "New Album", new RecordingProgress(), cts.Token));
        Assert.False(Directory.Exists(Path.Combine(_root, "New Artist", "New Album")));
    }

    // ── ComputeRenames (pure) ────────────────────────────────────────────────────

    [Fact]
    public void ComputeRenames_TargetsFilesThatDoNotMatchIndexAndTitle()
    {
        // Arrange — a track whose file is "track.flac" should become "01 - One.flac".
        var pool = Pool();
        var track = new TrackEntity("Artist/Album/track.flac")
        {
            Name = "One",
            Index = 1,
            MediaPoolId = pool.Id
        };
        var lookup = new Dictionary<MediaPoolId, string>
        {
            [pool.Id] = pool.RootPath
        };

        // Act
        var renames = AlbumFolderSyncService.ComputeRenames([track], lookup);

        // Assert
        var rename = Assert.Single(renames);
        Assert.Equal("01 - One.flac", Path.GetFileName(rename.TargetAbsolutePath));
    }

    [Fact]
    public void ComputeRenames_SkipsAlreadyCorrectlyNamedFiles()
    {
        // Arrange — the file already matches "{index} - {title}.{ext}".
        var pool = Pool();
        var track = new TrackEntity("Artist/Album/01 - One.flac")
        {
            Name = "One",
            Index = 1,
            MediaPoolId = pool.Id
        };
        var lookup = new Dictionary<MediaPoolId, string>
        {
            [pool.Id] = pool.RootPath
        };

        // Act
        var renames = AlbumFolderSyncService.ComputeRenames([track], lookup);

        // Assert
        Assert.Empty(renames);
    }

    [Fact]
    public void ComputeRenames_SkipsTracksWhosePoolIsUnknown()
    {
        // Arrange — the track's pool is not in the lookup, so it cannot be resolved to a path.
        var track = new TrackEntity("x/track.flac")
        {
            Name = "One",
            Index = 1,
            MediaPoolId = MediaPoolId.Generate()
        };

        // Act
        var renames = AlbumFolderSyncService.ComputeRenames([track], new Dictionary<MediaPoolId, string>());

        // Assert
        Assert.Empty(renames);
    }

    // ── ExecuteFilenameSync ──────────────────────────────────────────────────────

    [Fact]
    public void ExecuteFilenameSync_MovesFile_AndReturnsNewPaths()
    {
        // Arrange
        var dir = Path.Combine(_root, "Artist", "Album");
        Directory.CreateDirectory(dir);
        var current = Path.Combine(dir, "track.flac");
        var target = Path.Combine(dir, "01 - One.flac");
        File.WriteAllText(current, "audio");
        var trackId = TrackId.Generate();
        var plan = new FilenameSyncPlan([new FilenameRename(trackId, current, target, _root)], []);

        // Act
        var result = CreateService().ExecuteFilenameSync(plan);

        // Assert
        Assert.True(File.Exists(target));
        Assert.False(File.Exists(current));
        Assert.Equal(target, result.NewAbsolutePaths[trackId]);
        Assert.Empty(result.Failures);
    }

    [Fact]
    public void ExecuteFilenameSync_SkipsLockedFiles()
    {
        // Arrange — the file is listed as locked, so the rename must be skipped (file stays put).
        var dir = Path.Combine(_root, "Artist", "Album");
        Directory.CreateDirectory(dir);
        var current = Path.Combine(dir, "track.flac");
        var target = Path.Combine(dir, "01 - One.flac");
        File.WriteAllText(current, "audio");
        var plan = new FilenameSyncPlan(
            [new FilenameRename(TrackId.Generate(), current, target, _root)], ["track.flac"]);

        // Act
        var result = CreateService().ExecuteFilenameSync(plan);

        // Assert
        Assert.True(File.Exists(current));
        Assert.False(File.Exists(target));
        Assert.Empty(result.NewAbsolutePaths);
    }

    [Fact]
    public void ExecuteFilenameSync_MovesSidecarAlongsideAudio()
    {
        // Arrange — the audio file has a sidecar under .metadata/.
        var dir = Path.Combine(_root, "Artist", "Album");
        Directory.CreateDirectory(Path.Combine(dir, FileTypes.MetadataStoreName));
        var current = Path.Combine(dir, "track.flac");
        var target = Path.Combine(dir, "01 - One.flac");
        File.WriteAllText(current, "audio");
        File.WriteAllText(Path.Combine(dir, FileTypes.MetadataStoreName, "track.flac.json"), "{}");
        var plan = new FilenameSyncPlan([new FilenameRename(TrackId.Generate(), current, target, _root)], []);

        // Act
        CreateService().ExecuteFilenameSync(plan);

        // Assert — the sidecar followed the audio file's new name.
        Assert.True(File.Exists(Path.Combine(dir, FileTypes.MetadataStoreName, "01 - One.flac.json")));
        Assert.False(File.Exists(Path.Combine(dir, FileTypes.MetadataStoreName, "track.flac.json")));
    }

    [Fact]
    public void ExecuteFilenameSync_CapturesFailures()
    {
        // Arrange — the target directory does not exist, so File.Move throws and is captured.
        var dir = Path.Combine(_root, "Artist", "Album");
        Directory.CreateDirectory(dir);
        var current = Path.Combine(dir, "track.flac");
        File.WriteAllText(current, "audio");
        var target = Path.Combine(_root, "does", "not", "exist", "01 - One.flac");
        var plan = new FilenameSyncPlan([new FilenameRename(TrackId.Generate(), current, target, _root)], []);

        // Act
        var result = CreateService().ExecuteFilenameSync(plan);

        // Assert
        Assert.Single(result.Failures);
        Assert.Equal("track.flac", result.Failures[0].FileName);
    }

    // ── QueueFolderDeletionAsync: empty-ancestor pruning ─────────────────────────

    // Mirrors the real PendingDeletesService: queuing a path recursively deletes it. Lets these tests
    // assert the post-delete ancestor pruning against a real temp tree.
    private void StubPendingDeletesToDelete()
    {
        _pendingDeletes.AddAsync(Arg.Any<string>()).Returns(Task.CompletedTask).AndDoes(ci =>
        {
            var path = ci.Arg<string>();
            if (Directory.Exists(path))
            {
                Directory.Delete(path, true);
            }
        });
    }

    [Fact]
    public async Task QueueFolderDeletion_PrunesParentLeftEmptyByTheMove()
    {
        // Arrange — an artist rename: "Artist/Album" is removed and "Artist" is left holding nothing.
        StubPendingDeletesToDelete();
        var oldAlbumDir = Path.Combine(_root, "Artist", "Album");
        Directory.CreateDirectory(oldAlbumDir);
        File.WriteAllText(Path.Combine(oldAlbumDir, "01.flac"), "audio");

        // Act
        await CreateService().QueueFolderDeletionAsync(oldAlbumDir, _root);

        // Assert — both the album folder and its now-empty artist parent are gone.
        Assert.False(Directory.Exists(oldAlbumDir));
        Assert.False(Directory.Exists(Path.Combine(_root, "Artist")));
    }

    [Fact]
    public async Task QueueFolderDeletion_KeepsParentThatStillHoldsAnotherAlbum()
    {
        // Arrange — an album rename within the same artist: the artist folder still holds the renamed
        // album, so it must not be pruned.
        StubPendingDeletesToDelete();
        var oldAlbumDir = Path.Combine(_root, "Artist", "Old Album");
        Directory.CreateDirectory(oldAlbumDir);
        File.WriteAllText(Path.Combine(oldAlbumDir, "01.flac"), "audio");
        var newAlbumDir = Path.Combine(_root, "Artist", "New Album");
        Directory.CreateDirectory(newAlbumDir);
        File.WriteAllText(Path.Combine(newAlbumDir, "01.flac"), "audio");

        // Act
        await CreateService().QueueFolderDeletionAsync(oldAlbumDir, _root);

        // Assert — the old album folder is gone, the still-populated artist folder remains.
        Assert.False(Directory.Exists(oldAlbumDir));
        Assert.True(Directory.Exists(Path.Combine(_root, "Artist")));
    }

    [Fact]
    public async Task QueueFolderDeletion_NeverDeletesThePoolRoot()
    {
        // Arrange — pruning the empty artist folder leaves the pool root empty; it must still survive.
        StubPendingDeletesToDelete();
        var oldAlbumDir = Path.Combine(_root, "Artist", "Album");
        Directory.CreateDirectory(oldAlbumDir);
        File.WriteAllText(Path.Combine(oldAlbumDir, "01.flac"), "audio");

        // Act
        await CreateService().QueueFolderDeletionAsync(oldAlbumDir, _root);

        // Assert — ancestors below the root were pruned, but the pool root itself is left intact.
        Assert.False(Directory.Exists(Path.Combine(_root, "Artist")));
        Assert.True(Directory.Exists(_root));
    }

    // Synchronous IProgress that records every report, so progress can be asserted without a
    // synchronization context (the framework Progress<T> posts asynchronously).
    private sealed class RecordingProgress : IProgress<(int Current, string FileName)>
    {
        public List<(int Current, string FileName)> Reports { get; } = [];

        public void Report((int Current, string FileName) value)
        {
            Reports.Add(value);
        }
    }
}