// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections;
using System.Collections.Specialized;
using Albums.Plugin.Albums;
using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.Core.TypedIds;
using Aurena.UI;
using Aurena.UI.Common;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using AlbumEntity = Albums.Plugin.Data.Models.Album;
using AlbumSnapshot = Albums.Plugin.Data.Models.AlbumSnapshot;

namespace Albums.Plugin.Tests;

// VirtualizingAlbumCollection is the data-virtualizing ItemsSource for the album grid: it must
// expose the full count + change notifications while creating an AlbumGridItemViewModel only when
// an index is actually read, and bound by an LRU cache.
public sealed class VirtualizingAlbumCollectionTests
{
    private readonly IAlbumArtworkCacheService _artwork = Substitute.For<IAlbumArtworkCacheService>();
    private readonly IMemoryMessageBus _bus = Substitute.For<IMemoryMessageBus>();
    private readonly List<AlbumId> _created = [];
    private readonly IMediaPoolService _mediaPool = Substitute.For<IMediaPoolService>();

    [Fact]
    public void ResetTo_ExposesCountWithoutMaterializingAnyViewModel()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        sut.ResetTo(MakeAlbums(100));

        // Assert: the grid can size itself from Count alone; no VM is created until an index is read.
        Assert.Equal(100, sut.Count);
        Assert.Empty(_created);
    }

    [Fact]
    public void Indexer_CreatesViewModelOncePerAlbumAndCaches()
    {
        // Arrange
        var sut = CreateSut();
        sut.ResetTo(MakeAlbums(50));

        // Act
        _ = sut[0];
        _ = sut[10];
        _ = sut[0]; // repeat — should hit the cache

        // Assert: only the two distinct accessed indices produced VMs.
        Assert.Equal(2, _created.Count);
    }

    [Fact]
    public void Indexer_ReturnsSameInstanceForCachedAlbum()
    {
        // Arrange
        var sut = CreateSut();
        sut.ResetTo(MakeAlbums(5));

        // Act
        var first = sut[2];
        var second = sut[2];

        // Assert
        Assert.Same(first, second);
    }

    [Fact]
    public void Indexer_EvictsLeastRecentlyUsedBeyondCacheCap()
    {
        // Arrange: more albums than the cache cap (512), accessed in order so index 0 is the LRU.
        var albums = MakeAlbums(700);
        var sut = CreateSut();
        sut.ResetTo(albums);

        // Act
        for (var i = 0; i < 700; i++)
        {
            _ = sut[i];
        }

        _ = sut[0]; // evicted long ago → must be recreated

        // Assert: album 0 was materialized twice (initial + after eviction), proving the bound holds.
        Assert.Equal(2, _created.Count(id => id == albums[0].Id));
    }

    [Fact]
    public void AppendRange_RaisesAddWithCountAndStartIndex_WithoutMaterializing()
    {
        // Arrange
        var sut = CreateSut();
        sut.ResetTo(MakeAlbums(10));
        var events = CaptureChanges(sut);

        // Act
        sut.AppendRange(MakeAlbums(5));

        // Assert
        Assert.Equal(15, sut.Count);
        var add = Assert.Single(events, e => e.Action == NotifyCollectionChangedAction.Add);
        Assert.Equal(10, add.NewStartingIndex);
        Assert.Equal(5, add.NewItems!.Count);
        Assert.Empty(_created); // the Add carried placeholders, not real VMs
    }

    [Fact]
    public void Remove_RaisesRemoveAndShiftsTrailingIndices()
    {
        // Arrange
        var albums = MakeAlbums(5);
        var sut = CreateSut();
        sut.ResetTo(albums);
        var events = CaptureChanges(sut);

        // Act
        sut.Remove(albums[2].Id);

        // Assert
        Assert.Equal(4, sut.Count);
        var remove = Assert.Single(events, e => e.Action == NotifyCollectionChangedAction.Remove);
        Assert.Equal(2, remove.OldStartingIndex);
        // The album formerly at index 3 has shifted down into slot 2.
        Assert.Equal(albums[3].Id, ((AlbumGridItemViewModel)sut[2]!).Album.Id);
    }

    [Fact]
    public void Upsert_ExistingAlbum_UpdatesInPlaceWithoutChangeNotification()
    {
        // Arrange
        var albums = MakeAlbums(3);
        var sut = CreateSut();
        sut.ResetTo(albums);
        _ = sut[1]; // materialize so there is a cached VM to update
        var events = CaptureChanges(sut);
        var replacement = AlbumSnapshot.From(new AlbumEntity("Renamed", "Artist 1", 2001)
        {
            Id = albums[1].Id
        });

        // Act
        var added = sut.Upsert(replacement);

        // Assert
        Assert.False(added);
        Assert.Empty(events);
        Assert.Equal("Renamed", ((AlbumGridItemViewModel)sut[1]!).Album.Name);
    }

    [Fact]
    public void Upsert_NewAlbum_AppendsAndRaisesAdd()
    {
        // Arrange
        var sut = CreateSut();
        sut.ResetTo(MakeAlbums(3));
        var events = CaptureChanges(sut);

        // Act
        var added = sut.Upsert(AlbumSnapshot.From(new AlbumEntity("New", "Newcomer", 2024)));

        // Assert
        Assert.True(added);
        Assert.Equal(4, sut.Count);
        Assert.Contains(events, e => e.Action == NotifyCollectionChangedAction.Add && e.NewStartingIndex == 3);
    }

    [Fact]
    public void Reorder_RaisesResetAndAppliesNewOrder()
    {
        // Arrange
        var albums = MakeAlbums(5);
        var sut = CreateSut();
        sut.ResetTo(albums);
        var events = CaptureChanges(sut);
        var reversed = Enumerable.Reverse(albums).ToList();

        // Act
        sut.Reorder(reversed);

        // Assert
        Assert.Contains(events, e => e.Action == NotifyCollectionChangedAction.Reset);
        Assert.Equal(reversed.Select(a => a.Id), sut.Items.Select(a => a.Id));
    }

    [Fact]
    public void IndexOf_ResolvesByViewModelAlbumId()
    {
        // Arrange
        var sut = CreateSut();
        sut.ResetTo(MakeAlbums(5));
        var vm = (AlbumGridItemViewModel)sut[3]!;

        // Act + Assert
        Assert.Equal(3, sut.IndexOf(vm));
    }

    [Fact]
    public void ExposesIListAndCollectionChangedSurface()
    {
        // The POC proved ItemsSourceView throws unless the source is BOTH IList and
        // INotifyCollectionChanged; this guards that contract against regression.
        var sut = CreateSut();

        Assert.IsAssignableFrom<IList>(sut);
        Assert.IsAssignableFrom<INotifyCollectionChanged>(sut);
        Assert.True(sut.IsReadOnly);
        Assert.False(sut.IsFixedSize);
    }

    private static List<NotifyCollectionChangedEventArgs> CaptureChanges(
        VirtualizingItemsSource<AlbumSnapshot, AlbumGridItemViewModel, AlbumId> sut)
    {
        var events = new List<NotifyCollectionChangedEventArgs>();
        sut.CollectionChanged += (_, e) => events.Add(e);
        return events;
    }

    private VirtualizingItemsSource<AlbumSnapshot, AlbumGridItemViewModel, AlbumId> CreateSut()
    {
        return new VirtualizingItemsSource<AlbumSnapshot, AlbumGridItemViewModel, AlbumId>(
            album =>
            {
                _created.Add(album.Id);
                return new AlbumGridItemViewModel(
                    _artwork, _mediaPool, _bus, [], [],
                    Substitute.For<IServiceScopeFactory>(), Substitute.For<IWorkflowEngine>(),
                    Substitute.For<IFolderContentRemover>(), album);
            },
            album => album.Id,
            (vm, album) => vm.Album = album);
    }

    private static List<AlbumSnapshot> MakeAlbums(int count)
    {
        return Enumerable.Range(0, count)
            .Select(i => AlbumSnapshot.From(new AlbumEntity($"Album {i}", $"Artist {i}", (uint)(2000 + i))))
            .ToList();
    }
}