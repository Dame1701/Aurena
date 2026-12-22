// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Albums;
using Aurena.Core;
using Aurena.Core.MediaLibrary;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using NSubstitute;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Tests;

// Importing a chosen picture as an album's cover: it lands in the pool's artwork store, and a failure leaves
// the album as it was rather than escaping into the command.
public sealed class AlbumArtworkImporterTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"importer-{Guid.NewGuid():N}");
    private readonly IMediaPoolService _pools = Substitute.For<IMediaPoolService>();
    private readonly Models.AlbumSnapshot _album;

    public AlbumArtworkImporterTests()
    {
        Directory.CreateDirectory(_root);
        var pool = new MediaPool
        {
            Id = MediaPoolId.Generate(),
            Name = "Test",
            RootPath = _root
        };
        _pools.GetById(pool.Id).Returns(pool);
        _album = Models.AlbumSnapshot.From(new Models.Album("Album", "Artist", 2000) { MediaPoolId = pool.Id });
    }

    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public async Task The_picture_is_copied_into_the_pools_artwork_store()
    {
        // Arrange
        var source = Path.Combine(_root, "picked.jpg");
        await File.WriteAllTextAsync(source, "cover");

        // Act
        var imported = await new AlbumArtworkImporter(_pools).ImportAsync(_album, source);

        // Assert
        Assert.True(imported);
        Assert.Equal("cover", await File.ReadAllTextAsync(FileTypes.GetArtworkStorePath(_root, _album.Id)));
    }

    [Fact]
    public async Task A_picture_that_has_gone_missing_is_reported_as_not_imported()
    {
        // Act
        var imported = await new AlbumArtworkImporter(_pools).ImportAsync(_album, Path.Combine(_root, "gone.jpg"));

        // Assert
        Assert.False(imported);
    }

    [Fact]
    public async Task An_album_whose_pool_is_gone_imports_nothing()
    {
        // Arrange
        var orphan = Models.AlbumSnapshot.From(
            new Models.Album("Album", "Artist", 2000) { MediaPoolId = MediaPoolId.Generate() });

        // Act
        var imported = await new AlbumArtworkImporter(_pools).ImportAsync(orphan, Path.Combine(_root, "x.jpg"));

        // Assert
        Assert.False(imported);
    }
}
