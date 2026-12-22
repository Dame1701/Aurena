// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Albums;
using Albums.Plugin.Data.Models;
using Aurena.Core.TypedIds;

namespace Albums.Plugin.Tests;

public class FilenameSyncPlannerTests
{
    private static readonly MediaPoolId Pool = MediaPoolId.Generate();
    private static readonly string Root = Path.Combine("music", "pool");

    private static IReadOnlyDictionary<MediaPoolId, string> Lookup =>
        new Dictionary<MediaPoolId, string>
        {
            [Pool] = Root
        };

    [Fact]
    public void ComputeRenames_AlreadyCorrectName_IsExcluded()
    {
        // Arrange — file already matches "{index:D2} - {name}.ext"
        var track = Track(Path.Combine("Artist", "Album", "01 - Hey You.flac"), 1, "Hey You");

        // Act
        var renames = AlbumFolderSyncService.ComputeRenames([track], Lookup);

        // Assert
        Assert.Empty(renames);
    }

    [Fact]
    public void ComputeRenames_MismatchedName_IsIncludedWithTargetPath()
    {
        // Arrange
        var track = Track(Path.Combine("Artist", "Album", "track1.flac"), 3, "Comfortably Numb");

        // Act
        var rename = Assert.Single(AlbumFolderSyncService.ComputeRenames([track], Lookup));

        // Assert
        Assert.Equal(track.Id, rename.TrackId);
        Assert.Equal(Root, rename.PoolRoot);
        Assert.Equal(Path.Combine(Root, "Artist", "Album", "track1.flac"), rename.CurrentAbsolutePath);
        Assert.Equal(Path.Combine(Root, "Artist", "Album", "03 - Comfortably Numb.flac"), rename.TargetAbsolutePath);
    }

    [Fact]
    public void ComputeRenames_OnlyCaseDiffers_IsExcluded()
    {
        // Arrange — same name save for case; rename would be a no-op on case-insensitive paths
        var track = Track(Path.Combine("Artist", "Album", "01 - hey you.flac"), 1, "Hey You");

        // Act / Assert — FormatTrackFileName yields "01 - Hey You.flac", differing only by case
        Assert.Empty(AlbumFolderSyncService.ComputeRenames([track], Lookup));
    }

    [Fact]
    public void ComputeRenames_TrackInUnknownPool_IsExcluded()
    {
        // Arrange — track references a pool not present in the lookup
        var orphan = new AlbumTrack("track.flac")
        {
            MediaPoolId = MediaPoolId.Generate(),
            Index = 1,
            Name = "X"
        };

        // Act / Assert
        Assert.Empty(AlbumFolderSyncService.ComputeRenames([orphan], Lookup));
    }

    [Fact]
    public void ComputeRenames_SanitizesIllegalCharactersInTitle()
    {
        // Arrange — title with a path separator must not escape the directory
        var track = Track(Path.Combine("Artist", "Album", "raw.flac"), 2, "AC/DC Song");

        // Act
        var rename = Assert.Single(AlbumFolderSyncService.ComputeRenames([track], Lookup));

        // Assert — target stays in the album directory, slash sanitized out of the filename
        Assert.Equal(Path.Combine(Root, "Artist", "Album"), Path.GetDirectoryName(rename.TargetAbsolutePath));
        Assert.DoesNotContain("AC/DC", Path.GetFileName(rename.TargetAbsolutePath));
    }

    private static AlbumTrack Track(string relativePath, int index, string name)
        => new(relativePath)
        {
            MediaPoolId = Pool,
            Index = index,
            Name = name
        };
}