// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Albums;
using Aurena.Core;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TrackEntity = Albums.Plugin.Data.Models.AlbumTrack;

namespace Albums.Plugin.Tests;

// AlbumFolderSyncService now computes a rename's target folder (the move itself is the engine's copy node,
// §12.2), renames track files to match their index+title, and queues the old folder for deletion. It is file
// IO on plain paths, so these tests drive it against a throwaway temp directory: the pure
// ComputeNewAlbumDirectory + ComputeRenames diffs, the rename execution (locked-file skip, sidecar move,
// failure capture), and the empty-ancestor pruning on deletion.
public sealed class AlbumFolderSyncServiceTests : IDisposable
{
    private readonly IPendingFolderDeletes _pendingFolderDeletes = Substitute.For<IPendingFolderDeletes>();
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
        => new(_pendingFolderDeletes, NullLogger<AlbumFolderSyncService>.Instance);

    private MediaPool Pool()
        => new()
        {
            Id = MediaPoolId.Generate(),
            Name = "Main",
            RootPath = _root
        };

    // ── ComputeNewAlbumDirectory (pure) ──────────────────────────────────────────

    [Fact]
    public void ComputeNewAlbumDirectory_ReturnsSanitisedArtistAlbumPath()
    {
        // Arrange — a rename to a folder that does not yet exist.
        var oldDir = Path.Combine(_root, "Old Artist", "Album");

        // Act
        var newDir = AlbumFolderSyncService.ComputeNewAlbumDirectory(_root, oldDir, "New Artist", "New Album");

        // Assert
        Assert.Equal(Path.Combine(_root, "New Artist", "New Album"), newDir);
    }

    [Fact]
    public void ComputeNewAlbumDirectory_ReturnsNull_WhenTargetMatchesCurrent()
    {
        // Arrange — the "new" name resolves to the folder the album already lives in.
        var current = Path.Combine(_root, "Artist", "Album");

        // Act
        var newDir = AlbumFolderSyncService.ComputeNewAlbumDirectory(_root, current, "Artist", "Album");

        // Assert — no move needed.
        Assert.Null(newDir);
    }

    [Fact]
    public void ComputeNewAlbumDirectory_KeepsTheAlbumInItsSubFolder()
    {
        // Arrange — the album is filed in a sub-folder of the pool ("<pool>/Albums/<artist>/<album>"),
        // not directly at the pool root.
        var oldDir = Path.Combine(_root, "Albums", "Old Artist", "Album");

        // Act
        var newDir = AlbumFolderSyncService.ComputeNewAlbumDirectory(_root, oldDir, "New Artist", "New Album");

        // Assert — the rename stays inside "Albums" rather than hoisting the album to the pool root.
        Assert.Equal(Path.Combine(_root, "Albums", "New Artist", "New Album"), newDir);
    }

    [Fact]
    public void ComputeNewAlbumDirectory_ReturnsNull_WhenTargetMatchesCurrentFolderOnDisk()
    {
        // Arrange — the target resolves to the folder the album already occupies, and that folder exists.
        var current = Path.Combine(_root, "Artist", "Album");
        Directory.CreateDirectory(current);

        // Act
        var newDir = AlbumFolderSyncService.ComputeNewAlbumDirectory(_root, current, "Artist", "Album");

        // Assert — the album's own folder is not a naming conflict with itself.
        Assert.Null(newDir);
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
        Assert.Equal(Path.Combine("Artist", "Album", "01 - One.flac"), result.NewRelativePaths[trackId]);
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
            [new FilenameRename(TrackId.Generate(), current, target, _root)], [current]);

        // Act
        var result = CreateService().ExecuteFilenameSync(plan);

        // Assert
        Assert.True(File.Exists(current));
        Assert.False(File.Exists(target));
        Assert.Empty(result.NewRelativePaths);
    }

    [Fact]
    public void PlanThenExecute_LockedFileOnOneDisc_DoesNotBlockSameNamedFileOnAnother()
    {
        // Arrange — two discs each hold "01 Intro.flac"; the one on disc 1 is open elsewhere.
        var lockedTrack = TrackOnDisc("CD1");
        var freeTrack = TrackOnDisc("CD2");
        var lookup = new Dictionary<MediaPoolId, string> { [lockedTrack.MediaPoolId] = _root };
        using var held = File.Open(AbsolutePath(lockedTrack), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var service = CreateService();

        // Act
        var plan = service.PlanFilenameSync([lockedTrack, freeTrack], lookup);
        var result = service.ExecuteFilenameSync(plan);

        // Assert
        Assert.Single(plan.LockedFileNames);
        Assert.False(result.NewRelativePaths.ContainsKey(lockedTrack.Id));
        Assert.True(result.NewRelativePaths.ContainsKey(freeTrack.Id));
    }

    [Fact]
    public void PlanFilenameSync_ReadOnlyFile_IsNotReportedLocked()
    {
        // Arrange — a read-only file (e.g. on a NAS pool) is renameable; only a file in use is not.
        var track = TrackOnDisc("CD1");
        var lookup = new Dictionary<MediaPoolId, string> { [track.MediaPoolId] = _root };
        File.SetAttributes(AbsolutePath(track), FileAttributes.ReadOnly);

        // Act
        var plan = CreateService().PlanFilenameSync([track], lookup);

        // Assert
        Assert.Empty(plan.LockedFileNames);
        File.SetAttributes(AbsolutePath(track), FileAttributes.Normal);
    }

    private readonly MediaPoolId _poolId = MediaPoolId.Generate();

    private TrackEntity TrackOnDisc(string disc)
    {
        var relative = Path.Combine("Artist", "Album", disc, "01 Intro.flac");
        var absolute = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(absolute)!);
        File.WriteAllText(absolute, "audio");
        return new TrackEntity(relative.Replace('\\', '/'))
        {
            Name = "Intro",
            Index = 2,
            MediaPoolId = _poolId
        };
    }

    private string AbsolutePath(TrackEntity track) => Path.Combine(_root, track.FilePath);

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

    // ── DeleteFolderAsync: empty-ancestor pruning ─────────────────────────

    // Mirrors the real PendingFolderDeletes: queuing a path deletes what that album folder owns. Lets these
    // tests assert the post-delete ancestor pruning against a real temp tree.
    private void StubPendingDeletesToDelete()
    {
        _pendingFolderDeletes.AddAsync(Arg.Any<string>()).Returns(Task.CompletedTask).AndDoes(ci =>
        {
            var path = ci.Arg<string>();
            if (Directory.Exists(path))
            {
                AlbumFolder.DeleteOwned(path);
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
        await CreateService().DeleteFolderAsync(oldAlbumDir, _root);

        // Assert — both the album folder and its now-empty artist parent are gone.
        Assert.False(Directory.Exists(oldAlbumDir));
        Assert.False(Directory.Exists(Path.Combine(_root, "Artist")));
    }

    [Fact]
    public async Task QueueFolderDeletion_PrunesParent_LeftWithOnlyOsJunkFiles()
    {
        // Arrange — an artist rename on macOS: Finder has dropped a .DS_Store into the artist folder, so
        // once the album folder is gone the parent still holds that junk file. It should still be pruned —
        // otherwise every rename leaves an "empty" (junk-only) orphan behind.
        StubPendingDeletesToDelete();
        var artistDir = Path.Combine(_root, "Artist");
        var oldAlbumDir = Path.Combine(artistDir, "Album");
        Directory.CreateDirectory(oldAlbumDir);
        File.WriteAllText(Path.Combine(oldAlbumDir, "01.flac"), "audio");
        File.WriteAllText(Path.Combine(artistDir, ".DS_Store"), "junk");

        // Act
        await CreateService().DeleteFolderAsync(oldAlbumDir, _root);

        // Assert — the album folder and its junk-only artist parent are both gone.
        Assert.False(Directory.Exists(oldAlbumDir));
        Assert.False(Directory.Exists(artistDir));
    }

    [Fact]
    public async Task QueueFolderDeletion_KeepsParentHoldingARealStrayFile()
    {
        // Arrange — a real (non-junk) file the user put in the artist folder means it isn't ours to remove,
        // even though it holds no other album.
        StubPendingDeletesToDelete();
        var artistDir = Path.Combine(_root, "Artist");
        var oldAlbumDir = Path.Combine(artistDir, "Album");
        Directory.CreateDirectory(oldAlbumDir);
        File.WriteAllText(Path.Combine(oldAlbumDir, "01.flac"), "audio");
        File.WriteAllText(Path.Combine(artistDir, "notes.txt"), "keep me");

        // Act
        await CreateService().DeleteFolderAsync(oldAlbumDir, _root);

        // Assert — the album folder is gone, the parent with the real file survives.
        Assert.False(Directory.Exists(oldAlbumDir));
        Assert.True(Directory.Exists(artistDir));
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
        await CreateService().DeleteFolderAsync(oldAlbumDir, _root);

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
        await CreateService().DeleteFolderAsync(oldAlbumDir, _root);

        // Assert — ancestors below the root were pruned, but the pool root itself is left intact.
        Assert.False(Directory.Exists(Path.Combine(_root, "Artist")));
        Assert.True(Directory.Exists(_root));
    }
}