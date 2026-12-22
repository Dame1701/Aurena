// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Testing;
using Aurena.UI.TrackList;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Playlists.Plugin.Data.Models;
using Playlists.Plugin.Events;
using Playlists.Plugin.Import;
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
            _bus, Substitute.For<IAudioPlayService>(), new ImmediateDispatcher(), new TrackContextActions([]),
            Substitute.For<IRatingService>(), Substitute.For<IFavouriteService>(),
            NullLogger<PlaylistTrackListViewModel>.Instance);
        var refresher = Substitute.For<ISmartPlaylistRefresher>();
        return new PlaylistsViewModel(
            _bus,
            trackList,
            Substitute.For<IPlaylistImportService>(),
            NullLogger<PlaylistsViewModel>.Instance,
            p => new PlaylistViewModel(_bus, refresher, p),
            new ImmediateDispatcher());
    }

    private static PlaylistSnapshot Snapshot(string name)
        => PlaylistSnapshot.From(new Playlist(name));

    [Fact]
    public void PlaylistsAddedEvent_PopulatesPlaylists()
    {
        // Arrange
        var vm = CreateViewModel();

        // Act
        _bus.Publish(new PlaylistsAddedEvent([Snapshot("Mix A"), Snapshot("Mix B")]));

        // Assert
        Assert.Equal(2, vm.Playlists.Count);
    }

    [Fact]
    public void PlaylistsAddedEvent_SkipsDuplicatesAlreadyPresent()
    {
        // Arrange — one playlist already added.
        var vm = CreateViewModel();
        var existing = Snapshot("Existing");
        _bus.Publish(new PlaylistAddedEvent(existing));

        // Act — a batch that re-includes it plus a new one.
        _bus.Publish(new PlaylistsAddedEvent([existing, Snapshot("New")]));

        // Assert — the duplicate is skipped (existing + New = 2, not 3).
        Assert.Equal(2, vm.Playlists.Count);
    }

    [Fact]
    public void PlaylistAddedEvent_AddsOne()
    {
        // Arrange
        var vm = CreateViewModel();

        // Act
        _bus.Publish(new PlaylistAddedEvent(Snapshot("Solo")));

        // Assert
        var added = Assert.Single(vm.Playlists);
        Assert.Equal("Solo", added.Name);
    }

    [Fact]
    public void PlaylistUpdatedEvent_ReplacesTheStoredPlaylist()
    {
        // Arrange
        var vm = CreateViewModel();
        var original = Snapshot("Original");
        _bus.Publish(new PlaylistAddedEvent(original));

        // Act — an update with the same id but a renamed playlist.
        var renamed = PlaylistSnapshot.From(new Playlist("Renamed")
        {
            Id = original.Id
        });
        _bus.Publish(new PlaylistUpdatedEvent(renamed));

        // Assert
        Assert.Equal("Renamed", vm.Playlists.Single().Name);
    }

    [Fact]
    public void PlaylistRemovedEvent_RemovesThePlaylist()
    {
        // Arrange
        var vm = CreateViewModel();
        var playlist = Snapshot("Doomed");
        _bus.Publish(new PlaylistAddedEvent(playlist));

        // Act
        _bus.Publish(new PlaylistRemovedEvent(playlist.Id));

        // Assert
        Assert.Empty(vm.Playlists);
    }
}