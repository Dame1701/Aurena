// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Text.Json;
using Albums.Plugin.Albums;
using Microsoft.Extensions.Logging.Abstractions;

namespace Albums.Plugin.Tests;

// PendingDeletesService deletes old album folders, persisting a retry queue only for deletions that
// fail (e.g. a locked file). These tests drive it against a throwaway temp tree and assert the one
// rule that prevents data loss: a path that was deleted successfully must never linger in the queue,
// or a later ProcessAsync would re-delete whatever comes to occupy that same path.
public sealed class PendingDeletesServiceTests : IDisposable
{
    private readonly string _queueFile;
    private readonly string _root;

    public PendingDeletesServiceTests()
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

    private PendingDeletesService CreateService()
        => new(_queueFile, NullLogger<PendingDeletesService>.Instance);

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
        await service.ProcessAsync();

        // Assert — the live "A" folder (and the user's files) survive.
        Assert.True(Directory.Exists(liveA));
        Assert.True(File.Exists(Path.Combine(liveA, "track.flac")));
    }

    [Fact]
    public async Task Process_DeletesEntriesThatStillExist_AndClearsTheQueue()
    {
        // A genuinely queued (still-present) orphan is deleted on the next process pass, and the queue
        // is emptied afterwards.
        var service = CreateService();
        var orphan = SeedFolder("Orphan");
        await File.WriteAllTextAsync(_queueFile, $"[{JsonSerializer.Serialize(orphan)}]");

        await service.ProcessAsync();

        Assert.False(Directory.Exists(orphan));
        var remaining = await File.ReadAllTextAsync(_queueFile);
        Assert.Equal("[]", remaining);
    }
}