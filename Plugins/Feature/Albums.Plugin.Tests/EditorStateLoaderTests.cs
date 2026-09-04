// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.ObjectModel;
using Albums.Plugin.Metadata;
using Albums.Plugin.Tracks;
using Aurena.Core;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using NSubstitute;
using AlbumEntity = Albums.Plugin.Data.Models.Album;

namespace Albums.Plugin.Tests;

// EditorStateLoader is the editor's shared disk-state access (load saved sidecars + decide whether the
// folder needs a sync + resolve the album folder). These pin the folder-sync decision and the path
// resolution; the sidecar reads themselves are covered through the save/coordinator tests.
public sealed class EditorStateLoaderTests
{
    private readonly ITrackFingerprintCoordinator _fingerprint = Substitute.For<ITrackFingerprintCoordinator>();
    private readonly IMediaPoolService _mediaPool = Substitute.For<IMediaPoolService>();
    private readonly ISidecarService _sidecar = Substitute.For<ISidecarService>();

    private EditorStateLoader CreateLoader()
        => new(_mediaPool, _sidecar, _fingerprint);

    private static (AlbumEntity Album, TrackEditSession Session) AlbumWithFolder(string root, string directoryPath)
    {
        var pool = new MediaPool
        {
            Id = MediaPoolId.Generate(),
            Name = "Main",
            RootPath = root
        };
        var album = new AlbumEntity("Album", "Artist", 2000)
        {
            DirectoryPath = directoryPath,
            MediaPool = pool
        };
        var session = new TrackEditSession(new ObservableCollection<TrackViewModel>());
        return (album, session);
    }

    [Fact]
    public async Task LoadSavedState_FolderMatchesMetadata_ReturnsFalse()
    {
        // Arrange — the folder on disk already matches "{Artist}/{Album}".
        var (album, session) = AlbumWithFolder("/pool", Path.Combine("Artist", "Album"));

        // Act
        var folderSyncRequired = await CreateLoader().LoadSavedStateAsync([], album, session);

        // Assert
        Assert.False(folderSyncRequired);
    }

    [Fact]
    public async Task LoadSavedState_FolderInSubFolderMatchesMetadata_ReturnsFalse()
    {
        // Arrange — the album is filed under a sub-folder of the pool, and its "{Artist}/{Album}" tail
        // already matches its metadata.
        var (album, session) = AlbumWithFolder("/pool", Path.Combine("Albums", "Artist", "Album"));

        // Act
        var folderSyncRequired = await CreateLoader().LoadSavedStateAsync([], album, session);

        // Assert — living in a sub-folder is not a mismatch; offering a sync here would hoist the album
        // out of that sub-folder.
        Assert.False(folderSyncRequired);
    }

    [Fact]
    public async Task LoadSavedState_FolderDiffersFromMetadata_ReturnsTrue()
    {
        // Arrange — the folder no longer matches the album's name/artist, so a sync is offered.
        var (album, session) = AlbumWithFolder("/pool", Path.Combine("Old Artist", "Old Album"));

        // Act
        var folderSyncRequired = await CreateLoader().LoadSavedStateAsync([], album, session);

        // Assert
        Assert.True(folderSyncRequired);
    }

    [Fact]
    public async Task LoadSavedState_EmptyDirectoryPath_ReturnsFalse()
    {
        // Arrange — an album with no recorded folder can't be out of sync.
        var (album, session) = AlbumWithFolder("/pool", string.Empty);

        // Act
        var folderSyncRequired = await CreateLoader().LoadSavedStateAsync([], album, session);

        // Assert
        Assert.False(folderSyncRequired);
    }

    [Fact]
    public void ResolveAlbumDir_Resolvable_ReturnsAbsolutePath()
    {
        // Arrange
        var album = new AlbumEntity("Album", "Artist", 2000)
        {
            DirectoryPath = "Artist/Album"
        };
        _mediaPool.Resolve(album.MediaPoolId, "Artist/Album").Returns("/pool/Artist/Album");

        // Act / Assert
        Assert.Equal("/pool/Artist/Album", CreateLoader().ResolveAlbumDir(album));
    }

    [Fact]
    public void ResolveAlbumDir_Unresolvable_ReturnsNull()
    {
        // Arrange — an empty resolution (e.g. unknown pool) yields no usable directory.
        var album = new AlbumEntity("Album", "Artist", 2000)
        {
            DirectoryPath = "Artist/Album"
        };
        _mediaPool.Resolve(album.MediaPoolId, "Artist/Album").Returns(string.Empty);

        // Act / Assert
        Assert.Null(CreateLoader().ResolveAlbumDir(album));
    }
}