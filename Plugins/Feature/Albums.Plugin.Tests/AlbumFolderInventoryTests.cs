// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Albums;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Tests;

// What a rescan asks of the disk: which folders can hold the album's files, and which audio files are there now.
public sealed class AlbumFolderInventoryTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"inventory-{Guid.NewGuid():N}");
    private readonly MediaPool _pool;

    public AlbumFolderInventoryTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Artist", "Album", "CD2"));
        _pool = new MediaPool
        {
            Id = MediaPoolId.Generate(),
            Name = "Test",
            RootPath = _root
        };
    }

    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public void An_album_with_no_tracks_left_still_walks_its_own_folder()
    {
        // Arrange
        var album = new Models.Album("Album", "Artist", 2000);

        // Act
        var folders = AlbumFolderInventory.FoldersToWalk(album, Path.Combine("Artist", "Album"), _pool);

        // Assert
        Assert.Equal([Path.Combine(_root, "Artist", "Album")], folders);
    }

    [Fact]
    public void A_multi_disc_album_walks_the_folder_each_track_sits_in_as_well()
    {
        // Arrange
        var album = new Models.Album("Album", "Artist", 2000);
        album.Tracks.Add(new Models.AlbumTrack(Path.Combine("Artist", "Album", "CD2", "01.flac")));

        // Act
        var folders = AlbumFolderInventory.FoldersToWalk(album, Path.Combine("Artist", "Album"), _pool);

        // Assert
        Assert.Equal(2, folders.Count);
        Assert.Contains(Path.Combine(_root, "Artist", "Album", "CD2"), folders);
    }

    [Fact]
    public void Current_audio_files_are_pool_relative_and_leave_out_artwork_and_other_files()
    {
        // Arrange
        var folder = Path.Combine(_root, "Artist", "Album");
        File.WriteAllText(Path.Combine(folder, "01.flac"), "");
        File.WriteAllText(Path.Combine(folder, "cover.jpg"), "");
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "");

        // Act
        var files = AlbumFolderInventory.CurrentAudioFiles([folder, Path.Combine(_root, "Missing")], _pool);

        // Assert
        // Stored relative paths use '/' on every OS.
        Assert.Equal(["Artist/Album/01.flac"], files);
    }
}
