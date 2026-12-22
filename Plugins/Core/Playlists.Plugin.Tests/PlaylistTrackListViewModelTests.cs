// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.TypedIds;
using Aurena.Testing;
using Aurena.UI.TrackList;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Playlists.Plugin.Data.Models;
using Playlists.Plugin.Events;
using Playlists.Plugin.TrackList;

namespace Playlists.Plugin.Tests;

public sealed class PlaylistTrackListViewModelTests
{
    private readonly SyncBus _bus = new();
    private readonly IFavouriteService _favouriteService = Substitute.For<IFavouriteService>();
    private readonly IRatingService _ratingService = Substitute.For<IRatingService>();

    private PlaylistTrackListViewModel NewViewModel()
        => new(_bus, Substitute.For<IAudioPlayService>(), new ImmediateDispatcher(), new TrackContextActions([]),
            _ratingService, _favouriteService, NullLogger<PlaylistTrackListViewModel>.Instance);

    private static Playlist PlaylistWithTracks(params TrackId[] trackIds)
    {
        var playlist = new Playlist("Mix");
        for (var i = 0; i < trackIds.Length; i++)
        {
            playlist.PlaylistTracks.Add(new PlaylistTrack(SharedTestData.Source, trackIds[i].ToString())
            {
                Index = i,
                Name = $"Track {i}"
            });
        }

        return playlist;
    }

    [Fact]
    public void ShowCollection_populates_Items_from_the_playlists_ordered_tracks()
    {
        // Arrange
        var snapshot = PlaylistSnapshot.From(PlaylistWithTracks(TrackId.Generate(), TrackId.Generate(), TrackId.Generate()));
        var vm = NewViewModel();

        // Act
        vm.ShowCollection(snapshot, null);

        // Assert — every stored track becomes a row, and the opened snapshot is the selected collection.
        Assert.Equal(3, vm.Items.Count);
        Assert.Same(snapshot, vm.SelectedTrackCollection);
    }

    [Fact]
    public void ShowCollection_hydrates_each_rows_favourite_and_rating_from_the_services()
    {
        // Arrange — the first track is loved and rated; the second is neither.
        var loved = TrackId.Generate();
        var plain = TrackId.Generate();
        _favouriteService.IsFavourite(SharedTestData.Source, loved).Returns(true);
        _ratingService.GetRating(SharedTestData.Source, loved).Returns(4);
        var snapshot = PlaylistSnapshot.From(PlaylistWithTracks(loved, plain));
        var vm = NewViewModel();

        // Act
        vm.ShowCollection(snapshot, null);

        // Assert — each row carries the song's own state, read from the cross-cutting services.
        Assert.True(vm.Items[0].IsFavourite);
        Assert.Equal(4, vm.Items[0].Rating);
        Assert.False(vm.Items[1].IsFavourite);
        Assert.Equal(0, vm.Items[1].Rating);
    }

    [Fact]
    public void Toggling_a_rows_favourite_persists_it_through_the_service()
    {
        // Arrange
        var id = TrackId.Generate();
        var snapshot = PlaylistSnapshot.From(PlaylistWithTracks(id));
        var vm = NewViewModel();
        vm.ShowCollection(snapshot, null);

        // Act — the user clicks the heart on the playlist row.
        vm.Items[0].IsFavourite = true;

        // Assert — it wrote through to the cross-cutting service against the song's own key.
        _favouriteService.Received(1).SetFavouriteAsync(SharedTestData.Source, id, true);
    }

    [Fact]
    public void Toggling_a_rows_rating_persists_it_through_the_service()
    {
        // Arrange
        var id = TrackId.Generate();
        var snapshot = PlaylistSnapshot.From(PlaylistWithTracks(id));
        var vm = NewViewModel();
        vm.ShowCollection(snapshot, null);

        // Act
        vm.Items[0].Rating = 5;

        // Assert
        _ratingService.Received(1).SetRatingAsync(SharedTestData.Source, id, 5);
    }

    [Fact]
    public void A_favourite_change_from_elsewhere_updates_the_matching_row_live()
    {
        // Arrange
        var id = TrackId.Generate();
        var snapshot = PlaylistSnapshot.From(PlaylistWithTracks(id, TrackId.Generate()));
        var vm = NewViewModel();
        vm.ShowCollection(snapshot, null);
        Assert.False(vm.Items[0].IsFavourite);

        // Act — a favourite toggled in another view (or a Subsonic client) publishes this.
        _bus.Publish(new TrackFavouriteChangedEvent(SharedTestData.Source, id, true));

        // Assert — only the matching row reflects it.
        Assert.True(vm.Items[0].IsFavourite);
        Assert.False(vm.Items[1].IsFavourite);
    }

    [Fact]
    public void Deleting_the_open_playlist_navigates_back_to_the_grid()
    {
        var snapshot = PlaylistSnapshot.From(PlaylistWithTracks(TrackId.Generate()));
        var vm = NewViewModel();
        vm.ShowCollection(snapshot, null);

        MediaBrowserViewChangedEvent? navigated = null;
        _bus.Subscribe<MediaBrowserViewChangedEvent>(e => navigated = e);

        _bus.Publish(new PlaylistRemovedEvent(snapshot.Id));

        Assert.NotNull(navigated);
        Assert.Equal(MediaBrowserViewType.MediaPanels, navigated!.ViewType);
    }

    [Fact]
    public void Deleting_a_different_playlist_leaves_the_open_one_in_place()
    {
        var snapshot = PlaylistSnapshot.From(PlaylistWithTracks(TrackId.Generate()));
        var vm = NewViewModel();
        vm.ShowCollection(snapshot, null);

        MediaBrowserViewChangedEvent? navigated = null;
        _bus.Subscribe<MediaBrowserViewChangedEvent>(e => navigated = e);

        _bus.Publish(new PlaylistRemovedEvent(PlaylistId.Generate()));

        Assert.Null(navigated);
        Assert.Same(snapshot, vm.SelectedTrackCollection);
    }

    [Fact]
    public void ShowCollection_ignores_a_collection_that_is_not_a_playlist_snapshot()
    {
        // Post snapshot-boundary step 1: the detail view accepts a PlaylistSnapshot and nothing else. A
        // collection that isn't one (here an album, and equally a live Playlist entity) is dropped — the
        // live aggregate never reaches this view-model; only its frozen snapshot does.
        var vm = NewViewModel();

        vm.ShowCollection(SharedTestData.Album(tracks: SharedTestData.Track()), null);

        Assert.Empty(vm.Items);
        Assert.Null(vm.SelectedTrackCollection);
    }

    [Fact]
    public void AddTrack_appends_the_track_to_the_end_and_saves()
    {
        // Arrange
        var snapshot = PlaylistSnapshot.From(PlaylistWithTracks(TrackId.Generate(), TrackId.Generate()));
        var vm = NewViewModel();
        vm.ShowCollection(snapshot, null);
        var newId = TrackId.Generate();

        // Act
        vm.AddTrack(SharedTestData.Track(id: newId));

        // Assert — the save carries the new track appended at the next contiguous index.
        var saved = Assert.IsType<SavePlaylistEvent>(_bus.Published.Last());
        Assert.Equal(3, saved.Playlist.Tracks.Length);
        var appended = saved.Playlist.Tracks[^1];
        Assert.Equal(newId.ToString(), appended.TrackId);
        Assert.Equal(2, appended.Index);
    }

    [Fact]
    public void Renaming_a_playlist_saves_it_under_the_new_name()
    {
        // Arrange
        var snapshot = PlaylistSnapshot.From(PlaylistWithTracks(TrackId.Generate()));
        var vm = NewViewModel();
        vm.ShowCollection(snapshot, null);

        // Act — drive the rename through its bindable command surface, as the view does.
        vm.BeginRenamePlaylistCommand.Execute(null);
        vm.EditingPlaylistName = "Renamed";
        vm.CommitRenamePlaylistCommand.Execute(null);

        // Assert
        var saved = Assert.IsType<SavePlaylistEvent>(_bus.Published.Last());
        Assert.Equal("Renamed", saved.Playlist.Name);
    }

    [Fact]
    public void MoveTrack_reindexes_every_track_to_its_new_position()
    {
        // Arrange — A B C D, move A to just after C → expected order B C A D.
        var a = TrackId.Generate();
        var b = TrackId.Generate();
        var c = TrackId.Generate();
        var d = TrackId.Generate();
        var snapshot = PlaylistSnapshot.From(PlaylistWithTracks(a, b, c, d));

        var vm = NewViewModel();
        vm.ShowCollection(snapshot, null);
        var items = vm.Items;

        // Act
        vm.MoveTrack(items[0], items[2], false);

        // Assert — the saved playlist carries the new contiguous indices.
        var saved = Assert.IsType<SavePlaylistEvent>(_bus.Published.Last());
        var indexById = saved.Playlist.Tracks.ToDictionary(t => t.TrackId, t => t.Index);
        Assert.Equal(0, indexById[b.ToString()]);
        Assert.Equal(1, indexById[c.ToString()]);
        Assert.Equal(2, indexById[a.ToString()]);
        Assert.Equal(3, indexById[d.ToString()]);
    }
}