// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Artwork;
using Albums.Plugin.Artwork.Sources;
using Albums.Plugin.Data.Repository;
using Albums.Plugin.Events;
using Albums.Plugin.Metadata;
using Aurena.Core;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Tests;

// The artwork service's entry points: the sweep, the one-off fetch and the per-album request all promise the
// same thing — find art, store it, announce it — so a vendor-less album with a folder.jpg beside its tracks
// must get that art whichever way it is asked for. No vendor has art here unless a test supplies one, so only
// the folder.jpg fallback can supply it.
public sealed class ArtworkServiceTests : IDisposable
{
    private readonly Models.Album _album;
    private readonly SyncBus _bus = new();
    private readonly MediaPool _pool;
    private readonly IAlbumStoreDouble _repository = Substitute.For<IAlbumStoreDouble>();
    private readonly string _root;
    private readonly ServiceProvider _provider;

    public ArtworkServiceTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "aurena-artwork-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_root, TestData.AlbumDirectory));
        _pool = new MediaPool
        {
            Id = MediaPoolId.Generate(),
            RootPath = _root
        };
        _album = new Models.Album("Dreams", "Artist", 1990)
        {
            MediaPoolId = _pool.Id,
            DirectoryPath = TestData.AlbumDirectory
        };
        _repository.GetAlbumByIdReadOnlyAsync(_album.Id).Returns(_album);

        var services = new ServiceCollection();
        services.AddSingleton<IAlbumReader>(_repository);
        _provider = services.BuildServiceProvider();
    }

    public void Dispose()
    {
        _provider.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task GetArtwork_WhenNoVendorHasArtButTheAlbumFolderHoldsOne_UsesTheFolderImage()
    {
        // Arrange
        WriteFolderImage(TestData.FolderImageBytes);
        var sut = CreateSut();

        // Act
        var found = await sut.GetArtwork(_album);

        // Assert
        Assert.True(found);
        Assert.Equal(TestData.FolderImageBytes, await File.ReadAllBytesAsync(StorePath));
    }

    [Fact]
    public async Task GetArtwork_AnnouncesASnapshotWhoseArtworkPointsIntoTheRealPool()
    {
        // Arrange
        WriteFolderImage(TestData.FolderImageBytes);
        var sut = CreateSut();

        // Act
        await sut.GetArtwork(_album);

        // Assert
        var updated = Assert.Single(_bus.Published.OfType<AlbumUpdatedEvent>());
        Assert.Equal(StorePath, updated.Album.ArtworkPath);
        Assert.Same(_pool, _album.MediaPool);
    }

    [Fact]
    public async Task ArtworkRequest_WhenNoVendorHasArtButTheAlbumFolderHoldsOne_UsesTheFolderImage()
    {
        // Arrange
        WriteFolderImage(TestData.FolderImageBytes);
        StartRequestHandler();

        // Act
        _bus.Publish(new AlbumArtworkRequestEvent(_album.Id));

        // Assert
        Assert.Equal(TestData.FolderImageBytes, await File.ReadAllBytesAsync(StorePath));
        Assert.Single(_bus.Published.OfType<AlbumUpdatedEvent>());
    }

    [Fact]
    public async Task ArtworkRequest_WithForceReplace_OverwritesTheStoredArtwork()
    {
        // Arrange
        WriteFolderImage(TestData.FolderImageBytes);
        Directory.CreateDirectory(Path.GetDirectoryName(StorePath)!);
        await File.WriteAllBytesAsync(StorePath, TestData.StaleImageBytes);
        StartRequestHandler();

        // Act
        _bus.Publish(new AlbumArtworkRequestEvent(_album.Id, ForceReplace: true));

        // Assert
        Assert.Equal(TestData.FolderImageBytes, await File.ReadAllBytesAsync(StorePath));
    }

    [Fact]
    public void ArtworkRequest_WhenTheLookupFails_DoesNotEscapeTheHandler()
    {
        // Arrange
        _repository.GetAlbumByIdReadOnlyAsync(_album.Id).Throws(new InvalidOperationException("db unavailable"));
        StartRequestHandler();

        // Act
        var exception = Record.Exception(() => _bus.Publish(new AlbumArtworkRequestEvent(_album.Id)));

        // Assert
        Assert.Null(exception);
    }

    [Fact]
    public async Task GetArtwork_StoresTheFirstImageASourceFinds_AndAsksNoLaterSource()
    {
        // Arrange
        WriteFolderImage(TestData.FolderImageBytes);
        var empty = new FakeCoverArtSource(null);
        var first = new FakeCoverArtSource(TestData.VendorImageBytes);
        var later = new FakeCoverArtSource(TestData.StaleImageBytes);
        var sut = CreateSut(empty, first, later);

        // Act
        var found = await sut.GetArtwork(_album);

        // Assert
        Assert.True(found);
        Assert.Equal(TestData.VendorImageBytes, await File.ReadAllBytesAsync(StorePath));
        Assert.Equal(1, empty.Asked);
        Assert.Equal(1, first.Asked);
        Assert.Equal(0, later.Asked);
    }

    [Fact]
    public async Task GetArtwork_PassesTheAlbumsMusicBrainzIdsAndFolderToTheSources()
    {
        // Arrange
        _album.MbReleaseGroupId = "group-id";
        var source = new FakeCoverArtSource(null);
        var sut = CreateSut(source);

        // Act
        await sut.GetArtwork(_album);

        // Assert
        Assert.Equal("group-id", source.LastQuery!.MbReleaseGroupId);
        Assert.Equal(Path.Combine(_root, TestData.AlbumDirectory), source.LastQuery.AlbumDirectory);
        Assert.Equal(("Dreams", "Artist"), Assert.Single(source.LastQuery.NameCandidates));
    }

    private string StorePath =>FileTypes.GetArtworkStorePath(_root, _album.Id);

    private void WriteFolderImage(byte[] bytes)
        => File.WriteAllBytes(
            FileTypes.CreateArtworkFilename(Path.Combine(_root, TestData.AlbumDirectory)), bytes);

    private ArtworkService CreateSut(params ICoverArtSource[] vendors)
    {
        var pools = Substitute.For<IMediaPoolService>();
        pools.GetAllAsync().Returns([_pool]);
        pools.GetById(_pool.Id).Returns(_pool);

        // The vendors, then the album's own folder last, as the app registers them.
        ICoverArtSource[] sources = [.. vendors, new FolderCoverArtSource()];

        var sidecars = Substitute.For<ISidecarService>();
        sidecars.ReadAlbumAsync(Arg.Any<string>()).Returns((AlbumSidecar?)null);

        return new ArtworkService(
            sources,
            _provider.GetRequiredService<IServiceScopeFactory>(),
            pools,
            _bus,
            sidecars,
            NullLogger<ArtworkService>.Instance);
    }

    private void StartRequestHandler()
        => new AlbumArtworkRequestHandler(_bus, CreateSut(), NullLogger<AlbumArtworkRequestHandler>.Instance)
            .StartAsync(CancellationToken.None).GetAwaiter().GetResult();

    private sealed class FakeCoverArtSource(byte[]? image) : ICoverArtSource
    {
        public int Asked { get; private set; }

        public CoverArtQuery? LastQuery { get; private set; }

        public Task<byte[]?> FindAsync(CoverArtQuery query, CancellationToken cancellationToken)
        {
            Asked++;
            LastQuery = query;
            return Task.FromResult(image);
        }
    }

    private static class TestData
    {
        public const string AlbumDirectory = "Dreams";

        public static readonly byte[] VendorImageBytes = [7, 7, 7];

        public static readonly byte[] FolderImageBytes = [1, 2, 3];
        public static readonly byte[] StaleImageBytes = [9, 9];
    }
}
