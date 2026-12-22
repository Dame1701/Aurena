// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using Albums.Plugin.Albums;
using Microsoft.Extensions.Logging.Abstractions;

namespace Albums.Plugin.Tests;

// PendingFolderDeletes deletes old album folders, persisting a retry queue only for deletions that
// fail (e.g. a locked file). These tests drive it against a throwaway temp tree and assert the one
// rule that prevents data loss: a path that was deleted successfully must never linger in the queue,
// or a later ProcessAsync would re-delete whatever comes to occupy that same path.
public sealed class PendingFolderDeletesTests : IDisposable
{
    private readonly string _queueFile;
    private readonly string _root;

    public PendingFolderDeletesTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"aurena-pending-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);
        _queueFile = Path.Combine(_root, "pending_deletes.json");
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    private PendingFolderDeletes CreateService()
        => new(_queueFile, NullLogger<PendingFolderDeletes>.Instance);

    private static Task<bool> NoLiveAlbums(string path) => Task.FromResult(false);

    private string SeedFolder(string name)
    {
        var dir = Path.Combine(_root, name);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "track.flac"), "audio");
        return dir;
    }

    [Fact]
    public async Task Add_DeletesImmediately_AndLeavesNoQueuedEntry()
    {
        // Arrange
        var folder = SeedFolder("Old");

        // Act
        await CreateService().AddAsync(folder);

        // Assert — the folder is gone and nothing was persisted (a successful delete must not linger).
        Assert.False(Directory.Exists(folder));
        Assert.False(File.Exists(_queueFile));
    }

    [Fact]
    public async Task RenameThenRenameBack_DoesNotDeleteTheReoccupiedFolderOnNextProcess()
    {
        // This is the data-loss regression. Renaming an artist A→B deletes "A"; renaming back B→A
        // recreates a live "A". If the first delete left "A" in the queue, the next startup's
        // ProcessAsync would delete the now-live "A" and silently destroy the user's files.
        var service = CreateService();

        // Step 1 — rename A→B: queue deletion of the old "A" folder (it gets deleted immediately).
        var oldA = SeedFolder("A");
        await service.AddAsync(oldA);
        Assert.False(Directory.Exists(oldA));

        // Step 2 — rename back B→A: a fresh, live "A" folder now exists again.
        var liveA = SeedFolder("A");

        // Step 3 — next startup runs ProcessAsync.
        await service.ProcessAsync(NoLiveAlbums);

        // Assert — the live "A" folder (and the user's files) survive.
        Assert.True(Directory.Exists(liveA));
        Assert.True(File.Exists(Path.Combine(liveA, "track.flac")));
    }

    [Fact]
    public async Task Process_SkipsAndDropsAQueuedFolderThatIsALiveAlbumAgain()
    {
        // A delete that failed (a locked file) leaves the folder queued; the user then renames the album
        // back, so the path is a live album again. Deleting it at launch would destroy the album's files.
        var service = CreateService();
        var liveAgain = SeedFolder("Renamed Back");
        await File.WriteAllTextAsync(_queueFile, $"[{JsonSerializer.Serialize(liveAgain)}]");

        await service.ProcessAsync(path => Task.FromResult(path == liveAgain));

        Assert.True(File.Exists(Path.Combine(liveAgain, "track.flac")));
        Assert.Equal("[]", await File.ReadAllTextAsync(_queueFile));
    }

    [Fact]
    public async Task Process_DeletesEntriesThatStillExist_AndClearsTheQueue()
    {
        // A genuinely queued (still-present) orphan is deleted on the next process pass, and the queue
        // is emptied afterwards.
        var service = CreateService();
        var orphan = SeedFolder("Orphan");
        await File.WriteAllTextAsync(_queueFile, $"[{JsonSerializer.Serialize(orphan)}]");

        await service.ProcessAsync(NoLiveAlbums);

        Assert.False(Directory.Exists(orphan));
        var remaining = await File.ReadAllTextAsync(_queueFile);
        Assert.Equal("[]", remaining);
    }

    // ── What an album folder owns ────────────────────────────────────────────────
    // An album owns its own files and any sub-folder holding no audio. A sub-folder holding audio is another
    // album, so removing the folder must leave it (and therefore the folder) in place.

    [Fact]
    public async Task Add_KeepsASubFolderHoldingAnotherAlbum()
    {
        // Arrange — "Artist" was an album of one stray single, with a real album beneath it.
        var folder = SeedFolder("Artist");
        var nestedAlbum = SeedFolder(Path.Combine("Artist", "Album"));

        // Act
        await CreateService().AddAsync(folder);

        // Assert
        Assert.True(File.Exists(Path.Combine(nestedAlbum, "track.flac")));
    }

    [Fact]
    public async Task Add_RemovesTheAlbumsOwnFiles_WhenItKeepsTheFolderForAnotherAlbum()
    {
        // Arrange
        var folder = SeedFolder("Artist");
        SeedFolder(Path.Combine("Artist", "Album"));

        // Act
        await CreateService().AddAsync(folder);

        // Assert
        Assert.False(File.Exists(Path.Combine(folder, "track.flac")));
    }

    [Fact]
    public async Task Add_KeepsTheAlbumsNewFolder_WhenTheMoveWentIntoASubFolderOfTheOldOne()
    {
        // Arrange — an album filed loose as "Queen" renamed to Queen / Greatest Hits lands inside its old folder.
        var oldFolder = SeedFolder("Queen");
        var newFolder = SeedFolder(Path.Combine("Queen", "Greatest Hits"));

        // Act
        await CreateService().AddAsync(oldFolder);

        // Assert
        Assert.True(File.Exists(Path.Combine(newFolder, "track.flac")));
    }

    [Fact]
    public async Task Add_RemovesSubFoldersHoldingNoAudio_AndTheEmptiedFolder()
    {
        // Arrange
        var folder = SeedFolder("Album");
        var scans = Path.Combine(folder, "Scans");
        Directory.CreateDirectory(scans);
        File.WriteAllText(Path.Combine(scans, "back.jpg"), "image");
        File.WriteAllText(Path.Combine(folder, ".DS_Store"), "junk");

        // Act
        await CreateService().AddAsync(folder);

        // Assert
        Assert.False(Directory.Exists(folder));
    }
}