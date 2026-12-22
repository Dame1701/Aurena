// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Configuration;
using Aurena.Infrastructure.Data.Services;

namespace Aurena.Tests.Infrastructure;

// FileRemover is the policy seam over the platform trash: it reads the live DeletionSettings and, per delete,
// either routes to the OS trash or deletes permanently. These pin that branch — the whole point of the setting —
// with a recording fake trash so no real trash is touched.
public sealed class FileRemoverTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"aurena-fileremover-{Guid.NewGuid():N}");
    private readonly RecordingTrashService _trash = new();

    public FileRemoverTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    [Fact]
    public async Task PreferenceOn_RoutesDirectoryToTrash_WithoutPermanentlyDeleting()
    {
        var dir = Path.Combine(_root, "album");
        Directory.CreateDirectory(dir);
        var remover = new FileRemover(new DeletionSettings
        {
            MoveDeletedFilesToTrash = true
        }, _trash);

        await remover.RemoveAsync(dir);

        // Routed to the trash, and NOT erased by FileRemover (the trash owns what happens to it next).
        Assert.Equal([dir], _trash.Trashed);
        Assert.True(Directory.Exists(dir));
    }

    [Fact]
    public async Task PreferenceOn_RoutesFileToTrash()
    {
        var file = Path.Combine(_root, "track.flac");
        await File.WriteAllTextAsync(file, "audio");
        var remover = new FileRemover(new DeletionSettings
        {
            MoveDeletedFilesToTrash = true
        }, _trash);

        await remover.RemoveAsync(file);

        Assert.Equal([file], _trash.Trashed);
    }

    [Fact]
    public async Task PreferenceOff_DeletesDirectoryPermanently_WithoutTouchingTheTrash()
    {
        var dir = Path.Combine(_root, "album");
        Directory.CreateDirectory(dir);
        await File.WriteAllTextAsync(Path.Combine(dir, "t.flac"), "audio");
        var remover = new FileRemover(new DeletionSettings
        {
            MoveDeletedFilesToTrash = false
        }, _trash);

        await remover.RemoveAsync(dir);

        Assert.False(Directory.Exists(dir));
        Assert.Empty(_trash.Trashed);
    }

    [Fact]
    public async Task MissingPath_IsNoOp_EvenWithTrashPreferenceOn()
    {
        var remover = new FileRemover(new DeletionSettings
        {
            MoveDeletedFilesToTrash = true
        }, _trash);

        await remover.RemoveAsync(Path.Combine(_root, "does-not-exist"));

        Assert.Empty(_trash.Trashed);
    }

    private sealed class RecordingTrashService : ITrashService
    {
        public List<string> Trashed { get; } = [];

        public Task MoveToTrashAsync(string path, CancellationToken cancellationToken = default)
        {
            Trashed.Add(path);
            return Task.CompletedTask;
        }
    }
}