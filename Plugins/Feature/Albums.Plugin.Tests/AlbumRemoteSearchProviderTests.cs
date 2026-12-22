// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Repository;
using Albums.Plugin.Albums;
using Albums.Plugin.Data.Models;
using Albums.Plugin.Search;
using Aurena.Core;
using Aurena.Core.TypedIds;
using Aurena.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Albums.Plugin.Tests;

// The assistant/remote search over albums. It reads the same resident snapshots as the in-app and global
// search, so a query costs one batched track lookup rather than a database round trip per hit.
public sealed class AlbumRemoteSearchProviderTests
{
    private readonly AlbumCache _cache = new();
    private readonly IAlbumStoreDouble _repository = Substitute.For<IAlbumStoreDouble>();
    private readonly IAlbumSearch _search = Substitute.For<IAlbumSearch>();
    private readonly IServiceScopeFactory _scopeFactory = Substitute.For<IServiceScopeFactory>();

    public AlbumRemoteSearchProviderTests()
    {
        var provider = Substitute.For<IServiceProvider>();
        provider.GetService(typeof(IAlbumReader)).Returns(_repository);
        provider.GetService(typeof(IAlbumWriter)).Returns(_repository);
        var scope = Substitute.For<IServiceScope>();
        scope.ServiceProvider.Returns(provider);
        _scopeFactory.CreateScope().Returns(scope);
        _search.SearchAlbums(Arg.Any<string>()).Returns([]);
        _search.SearchTracks(Arg.Any<string>(), Arg.Any<int>()).Returns([]);
    }

    [Fact]
    public async Task SearchAsync_AlbumHit_IsReturnedFromTheResidentSnapshotWithoutALoadPerHit()
    {
        // Arrange
        var snapshot = Cached(TestData.Album);
        _search.SearchAlbums(TestData.Query).Returns([snapshot.Id]);
        _repository.GetTrackedAlbumByIdAsync(snapshot.Id).Returns(TestData.Album);
        var sut = CreateSut();

        // Act
        var results = (await sut.SearchAsync(TestData.Query)).ToList();

        // Assert
        var result = Assert.Single(results);
        Assert.Equal("album", result.Type);
        Assert.Equal(TestData.Album.Name, result.Title);
        Assert.Equal(TestData.Album.Artist, result.Artist);
        Assert.Equal(snapshot.CollectionId.ToString(), result.Id);
        await _repository.DidNotReceive().GetTrackedAlbumByIdAsync(Arg.Any<AlbumId>());
    }

    [Fact]
    public async Task SearchAsync_TrackHit_CarriesItsAlbumFromTheResidentSnapshot()
    {
        // Arrange
        var snapshot = Cached(TestData.Album);
        var track = new AlbumTrack("Time.flac")
        {
            Name = "Time",
            Index = 4
        };
        _search.SearchTracks(TestData.Query).Returns([(track.Id, snapshot.Id)]);
        _repository.GetTracksByIdsAsync(Arg.Any<IReadOnlyCollection<TrackId>>()).Returns([track]);
        _repository.GetTrackedAlbumByIdAsync(snapshot.Id).Returns(TestData.Album);
        var sut = CreateSut();

        // Act
        var results = (await sut.SearchAsync(TestData.Query)).ToList();

        // Assert
        var result = Assert.Single(results);
        Assert.Equal("track", result.Type);
        Assert.Equal("Time", result.Title);
        Assert.Equal(track.Id.ToString(), result.Id);
        Assert.Equal(TestData.Album.Name, result.Subtitle);
        Assert.Equal(snapshot.CollectionId.ToString(), result.CollectionId);
        await _repository.DidNotReceive().GetTrackedAlbumByIdAsync(Arg.Any<AlbumId>());
    }

    [Fact]
    public async Task SearchAsync_WhenAlreadyCancelled_Throws()
    {
        // Arrange
        var sut = CreateSut();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        // Act
        var exception = await Record.ExceptionAsync(() => sut.SearchAsync(TestData.Query, cancelled.Token));

        // Assert
        Assert.IsAssignableFrom<OperationCanceledException>(exception);
    }

    private AlbumSnapshot Cached(Album album)
    {
        var snapshot = AlbumSnapshot.From(album);
        _cache.Upsert(snapshot);
        return snapshot;
    }

    private AlbumRemoteSearchProvider CreateSut() => new(new AlbumLibraryQueryService(
        _scopeFactory,
        new SyncBus(),
        _search,
        Substitute.For<IMediaPoolService>(),
        _cache,
        new ConfigurationBuilder().Build(),
        NullLogger<AlbumLibraryQueryService>.Instance));

    private static class TestData
    {
        public const string Query = "dark";

        public static readonly Album Album = new("Dark Side of the Moon", "Pink Floyd", 1973);
    }
}
