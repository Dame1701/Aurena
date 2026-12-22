// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive.Concurrency;
using Aurena.Core.Abstractions;
using Aurena.Core.Configuration;
using Aurena.Core.Models;
using Aurena.Testing;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Playlists.Plugin.AudioMuse;
using Playlists.Plugin.Data.Models;
using Playlists.Plugin.Editor;
using Playlists.Plugin.Events;
using Playlists.Plugin.Services;
using Playlists.Plugin.Shared;
using Playlists.Plugin.SmartPlaylists;

namespace Playlists.Plugin.Tests;

// Behaviour of the playlists editor that is specific to smart playlists: their track list is read-only,
// and they can be snapshotted into an editable static playlist.
public sealed class SmartPlaylistEditorBehaviorTests
{
    private const string SmartDefinition = "{\"Root\":{\"kind\":\"group\",\"Operator\":0,\"Children\":[]}," +
                                           "\"Sorts\":[],\"MaxTracks\":null}";

    private static (PlaylistsEditorViewModel Vm, SyncBus Bus, ISmartPlaylistRefresher Refresher) CreateEditor()
    {
        var bus = new SyncBus();
        var refresher = Substitute.For<ISmartPlaylistRefresher>();
        // The refresher now returns the fresh snapshot; with no smart engine here, echo the input back so
        // the editor's load pipeline gets the same snapshot it selected.
        refresher.RefreshAsync(Arg.Any<TrackCollectionSnapshot>())
            .Returns(ci => Task.FromResult(ci.Arg<TrackCollectionSnapshot>()));
        var audioMuse = new AudioMuseClient(new AudioMuseSettings(), bus, NullLogger<AudioMuseClient>.Instance);
        var vm = new PlaylistsEditorViewModel(
            bus,
            NullLogger<PlaylistsEditorViewModel>.Instance,
            audioMuse,
            [TestData.TrackSource()],
            [],
            Substitute.For<ISmartPlaylistEditorLauncher>(),
            refresher,
            p => new PlaylistViewModel(bus, refresher, p),
            new ImmediateDispatcher(),
            CurrentThreadScheduler.Instance);
        return (vm, bus, refresher);
    }

    private static Playlist SmartPlaylistWithTracks(int trackCount)
    {
        var playlist = new Playlist("My Smart")
        {
            SmartRules = SmartDefinition
        };
        playlist.SyncTracks(Enumerable.Range(0, trackCount)
            .Select(i => new PlaylistTrack(SharedTestData.Source, Guid.NewGuid().ToString("N"))
            {
                Index = i,
                Name = $"Track {i}"
            })
            .ToList());
        return playlist;
    }

    [Fact]
    public void Selecting_a_smart_playlist_is_not_editable()
    {
        var (vm, bus, _) = CreateEditor();
        bus.Publish(new PlaylistAddedEvent(PlaylistSnapshot.From(SmartPlaylistWithTracks(2))));

        vm.SelectedPlaylist = vm.Playlists.Single();

        Assert.True(vm.SelectedPlaylist.IsSmart);
        Assert.False(vm.IsSelectedPlaylistEditable);
    }

    [Fact]
    public void Selecting_a_manual_playlist_is_editable()
    {
        var (vm, bus, _) = CreateEditor();
        bus.Publish(new PlaylistAddedEvent(PlaylistSnapshot.From(new Playlist("Manual"))));

        vm.SelectedPlaylist = vm.Playlists.Single();

        Assert.True(vm.IsSelectedPlaylistEditable);
    }

    [Fact]
    public void Smart_playlist_track_rows_are_read_only()
    {
        var (vm, bus, _) = CreateEditor();
        bus.Publish(new PlaylistAddedEvent(PlaylistSnapshot.From(SmartPlaylistWithTracks(3))));

        vm.SelectedPlaylist = vm.Playlists.Single();

        Assert.NotEmpty(vm.PlaylistTracks);
        Assert.All(vm.PlaylistTracks, t => Assert.False(t.IsEditable));
    }

    [Fact]
    public void Convert_to_static_publishes_a_manual_snapshot_of_the_tracks()
    {
        var (vm, bus, _) = CreateEditor();
        bus.Publish(new PlaylistAddedEvent(PlaylistSnapshot.From(SmartPlaylistWithTracks(3))));
        vm.SelectedPlaylist = vm.Playlists.Single();

        vm.ConvertToStaticPlaylistCommand.Execute(null);

        var added = bus.Published.OfType<AddPlaylistEvent>().Single();
        Assert.Null(added.Playlist.SmartRules); // a static (manual) playlist
        Assert.Equal("My Smart (static)", added.Playlist.Name);
        Assert.Equal(3, added.Playlist.Tracks.Length);
    }

    [Fact]
    public void Selecting_a_smart_playlist_re_runs_its_query()
    {
        var (vm, bus, refresher) = CreateEditor();
        bus.Publish(new PlaylistAddedEvent(PlaylistSnapshot.From(SmartPlaylistWithTracks(2))));

        vm.SelectedPlaylist = vm.Playlists.Single();

        // Selecting the smart playlist re-runs its query before the track list loads.
        refresher.Received().RefreshAsync(Arg.Is<TrackCollectionSnapshot>(p => ((PlaylistSnapshot)p).IsSmart));
    }

    [Fact]
    public void Convert_to_static_does_nothing_for_a_manual_playlist()
    {
        var (vm, bus, _) = CreateEditor();
        bus.Publish(new PlaylistAddedEvent(PlaylistSnapshot.From(new Playlist("Manual"))));
        vm.SelectedPlaylist = vm.Playlists.Single();

        vm.ConvertToStaticPlaylistCommand.Execute(null);

        Assert.Empty(bus.Published.OfType<AddPlaylistEvent>());
    }

    private static class TestData
    {
        // An "album" track source that resolves any stored track id to a named track, so the editor can
        // hydrate a smart playlist's rows.
        public static ITrackSource TrackSource()
        {
            var source = Substitute.For<ITrackSource>();
            source.SourceId.Returns(SharedTestData.Source);
            source.ResolveAsync(Arg.Any<string>())
                .Returns(ci => SharedTestData.Track(ci.Arg<string>(), sourceId: SharedTestData.Source));
            return source;
        }
    }
}