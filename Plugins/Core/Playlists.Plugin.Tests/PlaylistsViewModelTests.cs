using Aurena.Core;
using Aurena.Testing;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Playlists.Plugin.Data.Models;
using Playlists.Plugin.Events;
using Playlists.Plugin.MainView;
using Playlists.Plugin.Services;
using Playlists.Plugin.Shared;
using Playlists.Plugin.TrackList;

namespace Playlists.Plugin.Tests;

// PlaylistsViewModel maintains its Playlists collection in response to playlist events, marshalled
// onto the UI thread via IDispatcher. With an ImmediateDispatcher the updates run inline, so publishing
// add/update/remove events on the bus moves the collection synchronously. The child track-list view
// model shares the bus, so it is constructed with the same ImmediateDispatcher.
public sealed class PlaylistsViewModelTests
{
    private readonly SyncBus _bus = new();

    private PlaylistsViewModel CreateViewModel()
    {
        var trackList = new PlaylistTrackListViewModel(
            _bus, Substitute.For<IAudioPlayService>(), new ImmediateDispatcher());
        var refresher = Substitute.For<ISmartPlaylistRefresher>();
        return new PlaylistsViewModel(
            _bus, trackList, p => new PlaylistViewModel(_bus, refresher, p), new ImmediateDispatcher(),
            NullLogger<PlaylistsViewModel>.Instance);
    }

    private static Playlist Playlist(string name)
        => new(name);

    [Fact]
    public void PlaylistsAddedEvent_PopulatesPlaylists()
    {
        // Arrange
        var vm = CreateViewModel();

        // Act
        _bus.Publish(new PlaylistsAddedEvent([Playlist("Mix A"), Playlist("Mix B")]));

        // Assert
        Assert.Equal(2, vm.Playlists.Count);
    }

    [Fact]
    public void PlaylistsAddedEvent_SkipsDuplicatesAlreadyPresent()
    {
        // Arrange — one playlist already added.
        var vm = CreateViewModel();
        var existing = Playlist("Existing");
        _bus.Publish(new PlaylistAddedEvent(existing));

        // Act — a batch that re-includes it plus a new one.
        _bus.Publish(new PlaylistsAddedEvent([existing, Playlist("New")]));

        // Assert — the duplicate is skipped (existing + New = 2, not 3).
        Assert.Equal(2, vm.Playlists.Count);
    }

    [Fact]
    public void PlaylistAddedEvent_AddsOne()
    {
        // Arrange
        var vm = CreateViewModel();

        // Act
        _bus.Publish(new PlaylistAddedEvent(Playlist("Solo")));

        // Assert
        var added = Assert.Single(vm.Playlists);
        Assert.Equal("Solo", added.Playlist.Name);
    }

    [Fact]
    public void PlaylistUpdatedEvent_ReplacesTheStoredPlaylist()
    {
        // Arrange
        var vm = CreateViewModel();
        var original = Playlist("Original");
        _bus.Publish(new PlaylistAddedEvent(original));

        // Act — an update with the same id but a renamed playlist.
        var renamed = new Playlist("Renamed")
        {
            Id = original.Id
        };
        _bus.Publish(new PlaylistUpdatedEvent(renamed));

        // Assert
        Assert.Equal("Renamed", vm.Playlists.Single().Playlist.Name);
    }

    [Fact]
    public void PlaylistRemovedEvent_RemovesThePlaylist()
    {
        // Arrange
        var vm = CreateViewModel();
        var playlist = Playlist("Doomed");
        _bus.Publish(new PlaylistAddedEvent(playlist));

        // Act
        _bus.Publish(new PlaylistRemovedEvent(playlist.Id));

        // Assert
        Assert.Empty(vm.Playlists);
    }
}