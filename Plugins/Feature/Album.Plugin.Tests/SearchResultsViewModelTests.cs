using Album.Plugin.Events;
using Album.Plugin.Search;
using Aurena.Core.Abstractions;
using Aurena.Testing;
using Aurena.UI;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using AlbumEntity = Album.Plugin.Data.Models.Album;
using AlbumSnapshot = Album.Plugin.Data.Models.AlbumSnapshot;
using TrackEntity = Album.Plugin.Data.Models.AlbumTrack;

namespace Album.Plugin.Tests;

// SearchResultsViewModel reacts to search/album events and marshals its result collections onto the UI
// thread via the injected IDispatcher. With an ImmediateDispatcher the marshalled updates run inline, so
// publishing an event on the bus populates/clears the collections synchronously — the behaviour a remote
// or in-app search produces, asserted without a UI message loop.
public sealed class SearchResultsViewModelTests
{
    private readonly SyncBus _bus = new();

    private SearchResultsViewModel CreateViewModel()
        => new(
            _bus, Substitute.For<IAlbumArtworkCacheService>(), new ImmediateDispatcher(),
            NullLogger<SearchResultsViewModel>.Instance);

    private static AlbumEntity Album(string name = "Album", string artist = "Artist")
        => new(name, artist, 2000);

    // The events carry frozen snapshots now; the publishers freeze at the bus boundary, so the tests
    // build the events from frozen albums while asserting the same observable VM behaviour.
    private static AlbumSearchResultsEvent AlbumResults(params AlbumEntity[] albums)
        => new([.. albums.Select(AlbumSnapshot.From)]);

    private static TrackSearchResult TrackResult(AlbumEntity album, string trackName)
    {
        var track = new TrackEntity($"{trackName}.flac")
        {
            Name = trackName,
            Index = 1
        };
        return new TrackSearchResult(track, AlbumSnapshot.From(album));
    }

    // ── Album results ────────────────────────────────────────────────────────────

    [Fact]
    public void AlbumSearchResultsEvent_PopulatesAlbumPicker()
    {
        // Arrange
        var vm = CreateViewModel();

        // Act
        _bus.Publish(AlbumResults(Album("A"), Album("B")));

        // Assert
        Assert.Equal(2, vm.AlbumPicker.Results.Count);
        Assert.True(vm.HasAlbumResults);
        Assert.False(vm.HasNoAlbumOrTrackResults);
    }

    // ── Track results ────────────────────────────────────────────────────────────

    [Fact]
    public void TrackSearchResultsEvent_PopulatesTrackResults()
    {
        // Arrange
        var vm = CreateViewModel();
        var album = Album();

        // Act
        _bus.Publish(new TrackSearchResultsEvent([TrackResult(album, "Song 1"), TrackResult(album, "Song 2")]));

        // Assert
        Assert.Equal(2, vm.TrackResults.Count);
        Assert.True(vm.HasTrackResults);
    }

    // ── Clear ────────────────────────────────────────────────────────────────────

    [Fact]
    public void Clear_EmptiesBothResultSets()
    {
        // Arrange — seed both album and track results.
        var vm = CreateViewModel();
        var album = Album();
        _bus.Publish(AlbumResults(album));
        _bus.Publish(new TrackSearchResultsEvent([TrackResult(album, "Song")]));

        // Act
        vm.Clear();

        // Assert
        Assert.Empty(vm.AlbumPicker.Results);
        Assert.Empty(vm.TrackResults);
        Assert.True(vm.HasNoAlbumOrTrackResults);
    }

    // ── Album deleted ────────────────────────────────────────────────────────────

    [Fact]
    public void DeleteAlbumRequestEvent_RemovesAlbumAndItsTracks()
    {
        // Arrange — two albums, each with a track result.
        var vm = CreateViewModel();
        var keep = Album("Keep");
        var remove = Album("Remove");
        _bus.Publish(AlbumResults(keep, remove));
        _bus.Publish(new TrackSearchResultsEvent([TrackResult(keep, "K"), TrackResult(remove, "R")]));

        // Act
        _bus.Publish(new DeleteAlbumRequestEvent(remove.Id, false));

        // Assert — the deleted album and any of its track results are gone; the other stays.
        Assert.Single(vm.AlbumPicker.Results);
        var track = Assert.Single(vm.TrackResults);
        Assert.Equal(keep.Id, track.Album.Id);
    }

    // ── Album updated ────────────────────────────────────────────────────────────

    [Fact]
    public void AlbumUpdatedEvent_UnknownAlbum_IsIgnored()
    {
        // Arrange — one known album in the results.
        var vm = CreateViewModel();
        _bus.Publish(AlbumResults(Album("Known")));

        // Act — an update for an album not in the results must not add or change anything.
        _bus.Publish(new AlbumUpdatedEvent(AlbumSnapshot.From(Album("Stranger"))));

        // Assert
        Assert.Single(vm.AlbumPicker.Results);
    }

    // A search result is a bus payload (TrackSearchResultsEvent) and also an in-process drag source, so
    // its track must be a deeply-immutable snapshot — never the live AlbumTrack. The result freezes at
    // construction: the carried track is a distinct instance that rejects mutation (a snapshot throws on
    // a rating write, where the live entity would accept it).
    [Fact]
    public void TrackSearchResult_FreezesTheLiveTrack_SoTheBusPayloadIsImmutable()
    {
        var live = new TrackEntity("Commando.flac")
        {
            Name = "Commando",
            Rating = 3
        };

        var result = new TrackSearchResult(live, AlbumSnapshot.From(Album("Hits")));

        Assert.NotSame(live, result.Track);
        Assert.Throws<NotSupportedException>(() => ((IRatableTrack)result.Track).Rating = 5);
    }
}