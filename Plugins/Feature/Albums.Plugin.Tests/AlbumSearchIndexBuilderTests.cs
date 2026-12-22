// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Albums;
using Albums.Plugin.Search;
using Aurena.Core.Events;
using Aurena.Core.TypedIds;
using Aurena.Testing;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Tests;

// The resumable search-index build, isolated in AlbumSearchIndexBuilder. These cover the skip/hydrate
// and progress-reporting logic — the crash-resume behaviour the scan-lifecycle tests never exercise
// (they stub an empty database).
public sealed class AlbumSearchIndexBuilderTests
{

    private readonly AlbumSearchIndexBuilder _builder;
    private readonly SyncBus _bus = new();
    private readonly IAlbumStoreDouble _repository = Substitute.For<IAlbumStoreDouble>();
    private readonly IAlbumSearchIndex _index = Substitute.For<IAlbumSearchIndex>();
    private readonly IAlbumSearch _search = Substitute.For<IAlbumSearch>();

    public AlbumSearchIndexBuilderTests()
    {
        _builder = new AlbumSearchIndexBuilder(_index, _search, _bus, NullLogger<AlbumSearchIndexBuilder>.Instance);
    }

    [Fact]
    public async Task EmptyDatabase_PublishesPreparing_ThenStopsWithoutWalking()
    {
        // Arrange
        _repository.GetAllAlbumIdsAsync().Returns(new List<AlbumId>());

        // Act
        await _builder.BuildAsync(_repository, CancellationToken.None);

        // Assert
        Assert.Contains(_bus.Published, e => e is LibraryIndexingProgressEvent { Current: 0, Total: 0 });
        _search.DidNotReceive().GetIndexedAlbumIds(Arg.Any<IReadOnlyCollection<AlbumId>>());
        await _repository.DidNotReceive().GetAlbumsByIdsWithTracksAsync(Arg.Any<IReadOnlyCollection<AlbumId>>());
    }

    [Fact]
    public async Task HydratesAndIndexesOnlyTheMissingIds()
    {
        // Arrange — one of three ids is already in the persisted index
        var indexed = AlbumId.Generate();
        var missingA = AlbumId.Generate();
        var missingB = AlbumId.Generate();
        _repository.GetAllAlbumIdsAsync().Returns(new List<AlbumId>
        {
            indexed,
            missingA,
            missingB
        });
        _search.GetIndexedAlbumIds(Arg.Any<IReadOnlyCollection<AlbumId>>())
            .Returns(new HashSet<AlbumId>
            {
                indexed
            });
        _repository.GetAlbumsByIdsWithTracksAsync(Arg.Any<IReadOnlyCollection<AlbumId>>())
            .Returns(new List<Models.Album>());

        // Act
        await _builder.BuildAsync(_repository, CancellationToken.None);

        // Assert — only the two absent ids are hydrated for indexing
        await _repository.Received(1).GetAlbumsByIdsWithTracksAsync(
            Arg.Is<IReadOnlyCollection<AlbumId>>(ids =>
                ids.Count == 2 && ids.Contains(missingA) && ids.Contains(missingB) && !ids.Contains(indexed)));
    }

    [Fact]
    public async Task AllAlreadyIndexed_HydratesNothing()
    {
        // Arrange — every id is already indexed (the fast already-current path)
        var ids = new List<AlbumId>
        {
            AlbumId.Generate(),
            AlbumId.Generate()
        };
        _repository.GetAllAlbumIdsAsync().Returns(ids);
        _search.GetIndexedAlbumIds(Arg.Any<IReadOnlyCollection<AlbumId>>()).Returns(ids.ToHashSet());

        // Act
        await _builder.BuildAsync(_repository, CancellationToken.None);

        // Assert
        await _repository.DidNotReceive().GetAlbumsByIdsWithTracksAsync(Arg.Any<IReadOnlyCollection<AlbumId>>());
    }

    [Fact]
    public async Task ReportsProgressOverFullCount()
    {
        // Arrange
        var ids = new List<AlbumId>
        {
            AlbumId.Generate(),
            AlbumId.Generate(),
            AlbumId.Generate()
        };
        _repository.GetAllAlbumIdsAsync().Returns(ids);
        _search.GetIndexedAlbumIds(Arg.Any<IReadOnlyCollection<AlbumId>>()).Returns(ids.ToHashSet());

        // Act
        await _builder.BuildAsync(_repository, CancellationToken.None);

        // Assert — final progress event reports every album processed against the full total
        var progress = _bus.Published.OfType<LibraryIndexingProgressEvent>().Last();
        Assert.Equal(ids.Count, progress.Total);
        Assert.Equal(ids.Count, progress.Current);
    }

    [Fact]
    public async Task AlreadyCancelledToken_ThrowsBeforeHydrating()
    {
        // Arrange
        _repository.GetAllAlbumIdsAsync().Returns(new List<AlbumId>
        {
            AlbumId.Generate()
        });
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        // Act / Assert
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _builder.BuildAsync(_repository, cts.Token));
        await _repository.DidNotReceive().GetAlbumsByIdsWithTracksAsync(Arg.Any<IReadOnlyCollection<AlbumId>>());
    }
}