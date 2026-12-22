// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Infrastructure.Data.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aurena.Tests.Infrastructure;

// FolderContentRemover is what stops a collection delete taking the folder's other occupants with it: an
// album's three wavs sharing a folder with a hundred retro tunes, or with the user's own scans and notes.
// These pin both halves — what it removes, and what it must leave standing.
public sealed class FolderContentRemoverTests : IDisposable
{
    private readonly string _poolRoot = Path.Combine(Path.GetTempPath(), $"aurena-foldercontent-{Guid.NewGuid():N}");
    private readonly FolderContentRemover _remover;

    public FolderContentRemoverTests()
    {
        Directory.CreateDirectory(_poolRoot);

        // Permanent deletes (trash preference off) so the assertions read straight off the file system.
        _remover = new FolderContentRemover(
            new FileRemover(new DeletionSettings
            {
                MoveDeletedFilesToTrash = false
            }, new UnusedTrashService()),
            NullLogger<FolderContentRemover>.Instance);
    }

    public void Dispose()
    {
        if (Directory.Exists(_poolRoot))
        {
            Directory.Delete(_poolRoot, true);
        }
    }

    [Fact]
    public async Task OwnedFilesOnly_LeavesForeignFilesAndTheirFolderIntact()
    {
        // The reported bug: an album of three wavs sharing its folder with a pile of retro tunes.
        var dir = CreateFolder("Mixed");
        var owned = new[]
        {
            CreateFile(dir, "01 One.wav"), CreateFile(dir, "02 Two.wav"), CreateFile(dir, "03 Three.wav")
        };
        var foreign = CreateFile(dir, "Ninja.sid");

        await _remover.RemoveAsync(dir, owned, FileDeletionScope.OwnedFilesOnly, _poolRoot);

        Assert.All(owned, path => Assert.False(File.Exists(path)));
        Assert.True(File.Exists(foreign));
        Assert.True(Directory.Exists(dir));
    }

    [Fact]
    public async Task OwnedFilesOnly_RemovesTheFolderWhenNothingButOsJunkIsLeft()
    {
        var dir = CreateFolder("Ours Alone");
        var owned = new[] { CreateFile(dir, "01 One.wav") };
        CreateFile(dir, ".DS_Store");

        await _remover.RemoveAsync(dir, owned, FileDeletionScope.OwnedFilesOnly, _poolRoot);

        Assert.False(Directory.Exists(dir));
    }

    [Fact]
    public async Task OwnedFilesOnly_PrunesTheEmptiedMetadataFolder_ButKeepsOneStillHoldingASidecar()
    {
        // Sidecars for our tracks go with them; a sidecar belonging to something else keeps the store alive.
        var dir = CreateFolder("Mixed");
        var metadata = CreateFolder(Path.Combine("Mixed", FileTypes.MetadataStoreName));
        var ownedTrack = CreateFile(dir, "01 One.wav");
        var ownedSidecar = CreateFile(metadata, "01 One.wav.json");

        var otherDir = CreateFolder("Ours Alone");
        var otherMetadata = CreateFolder(Path.Combine("Ours Alone", FileTypes.MetadataStoreName));
        var otherTrack = CreateFile(otherDir, "01 One.wav");
        CreateFile(otherMetadata, "someone else.wav.json");

        CreateFile(dir, "Ninja.sid");

        await _remover.RemoveAsync(dir, [ownedTrack, ownedSidecar], FileDeletionScope.OwnedFilesOnly, _poolRoot);
        await _remover.RemoveAsync(
            otherDir, [otherTrack, Path.Combine(otherMetadata, "01 One.wav.json")],
            FileDeletionScope.OwnedFilesOnly, _poolRoot);

        Assert.False(Directory.Exists(metadata));
        Assert.True(Directory.Exists(dir));
        Assert.True(Directory.Exists(otherMetadata));
    }

    [Fact]
    public async Task OwnedFilesOnly_RemovesOwnedContentLivingOutsideTheFolder()
    {
        // Album artwork is cached at the pool root, not in the album's folder — deleting the album has to
        // take it too, or every deleted album leaks a JPEG there forever.
        var dir = CreateFolder("Album");
        var track = CreateFile(dir, "01 One.wav");
        var artworkStore = CreateFolder(FileTypes.ArtworkStoreName);
        var artwork = CreateFile(artworkStore, "album-id.jpg");
        CreateFile(artworkStore, "another-album.jpg");

        await _remover.RemoveAsync(dir, [track, artwork], FileDeletionScope.OwnedFilesOnly, _poolRoot);

        Assert.False(File.Exists(artwork));
        Assert.True(File.Exists(Path.Combine(artworkStore, "another-album.jpg")));
    }

    [Fact]
    public async Task EntireFolder_RemovesEverythingIncludingOwnedContentOutsideIt()
    {
        var dir = CreateFolder("Mixed");
        var track = CreateFile(dir, "01 One.wav");
        CreateFile(dir, "Ninja.sid");
        var artwork = CreateFile(CreateFolder(FileTypes.ArtworkStoreName), "album-id.jpg");

        await _remover.RemoveAsync(dir, [track, artwork], FileDeletionScope.EntireFolder, _poolRoot);

        Assert.False(Directory.Exists(dir));
        Assert.False(File.Exists(artwork));
    }

    [Fact]
    public async Task None_TouchesNothing()
    {
        var dir = CreateFolder("Album");
        var track = CreateFile(dir, "01 One.wav");

        await _remover.RemoveAsync(dir, [track], FileDeletionScope.None, _poolRoot);

        Assert.True(File.Exists(track));
    }

    // A pool pointed straight at a folder of tunes: the collection's folder IS the pool root. "The whole
    // folder" there would mean the entire library pool — every other collection in it, and the shared artwork
    // store — which is never what deleting one collection means, so only the owned files go.
    [Theory]
    [InlineData(FileDeletionScope.OwnedFilesOnly)]
    [InlineData(FileDeletionScope.EntireFolder)]
    public async Task ThePoolRoot_KeepsItselfAndItsOtherOccupants(FileDeletionScope scope)
    {
        var track = CreateFile(_poolRoot, "Ninja.sid");
        var otherCollection = CreateFolder("Someone Else");
        var artwork = CreateFile(CreateFolder(FileTypes.ArtworkStoreName), "another-album.jpg");

        await _remover.RemoveAsync(_poolRoot, [track], scope, _poolRoot);

        Assert.True(Directory.Exists(_poolRoot));
        Assert.False(File.Exists(track));
        Assert.True(Directory.Exists(otherCollection));
        Assert.True(File.Exists(artwork));
    }

    // Only the folders our own removal emptied are pruned: a folder that was already empty before the delete
    // is someone else's business, and a delete is no licence to tidy it away.
    [Fact]
    public async Task OwnedFilesOnly_LeavesAnUnrelatedEmptyFolderAlone()
    {
        var dir = CreateFolder("Mixed");
        var owned = CreateFile(dir, "01 One.wav");
        var unrelated = CreateFolder(Path.Combine("Mixed", "Scans"));
        CreateFile(dir, "Ninja.sid");

        await _remover.RemoveAsync(dir, [owned], FileDeletionScope.OwnedFilesOnly, _poolRoot);

        Assert.True(Directory.Exists(unrelated));
    }

    [Fact]
    public async Task Inspect_CountsForeignFilesRecursively_IgnoringOsJunkAndOwnedPaths()
    {
        var dir = CreateFolder("Mixed");
        var owned = CreateFile(dir, "01 One.wav");
        CreateFile(dir, ".DS_Store");
        CreateFile(dir, "Ninja.sid");
        CreateFile(CreateFolder(Path.Combine("Mixed", "Extras")), "sleeve notes.txt");

        var report = await _remover.InspectAsync(dir, [owned]);

        Assert.Equal(2, report.ForeignFileCount);
        Assert.True(report.HasForeignContent);
        Assert.Contains("Ninja.sid", report.SampleNames);
        Assert.Contains("sleeve notes.txt", report.SampleNames);
    }

    [Fact]
    public async Task Inspect_ReportsNothingForAFolderHoldingOnlyOurOwnFiles()
    {
        var dir = CreateFolder("Ours Alone");
        var owned = CreateFile(dir, "01 One.wav");
        CreateFile(dir, "Thumbs.db");

        var report = await _remover.InspectAsync(dir, [owned]);

        Assert.False(report.HasForeignContent);
        Assert.Empty(report.SampleNames);
    }

    [Fact]
    public async Task Inspect_ReportsNothingForAFolderThatHasGone()
    {
        var report = await _remover.InspectAsync(Path.Combine(_poolRoot, "vanished"), []);

        Assert.False(report.HasForeignContent);
    }

    private string CreateFolder(string relativePath)
    {
        var path = Path.Combine(_poolRoot, relativePath);
        Directory.CreateDirectory(path);
        return path;
    }

    private static string CreateFile(string directory, string name)
    {
        var path = Path.Combine(directory, name);
        File.WriteAllText(path, "content");
        return path;
    }

    // The trash preference is off throughout, so nothing should ever reach a trash service.
    private sealed class UnusedTrashService : ITrashService
    {
        public Task MoveToTrashAsync(string path, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("The trash preference is off; nothing should be trashed.");
    }
}
