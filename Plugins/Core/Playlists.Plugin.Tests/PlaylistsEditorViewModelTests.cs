// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive.Concurrency;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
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

// Tests for PlaylistsEditorViewModel. Every test builds the view model through CreateEditor, which wires
// it to a deterministic SyncBus (inline dispatch) + ImmediateDispatcher + CurrentThreadScheduler, so the
// event handlers and the track-load pipeline (including its Switch()/cancellation) all run synchronously
// on the test thread. Display now comes from each row's denormalised columns, so the load's only async
// suspension point is the smart-playlist refresh; that refresh is gated (GatedRefresher) so a load can be
// suspended exactly at its await and completed on demand — the lever the rapid-switching tests use to
// force interleavings.
public sealed class PlaylistsEditorViewModelTests
{
    public PlaylistsEditorViewModelTests()
    {
        // Guarantee awaited resolves resume inline on the thread that completes them, not on an xUnit
        // async context, so the pipeline is fully synchronous and observable between steps.
        SynchronizationContext.SetSynchronizationContext(null);
    }

    // ---------------------------------------------------------------------------------------------
    //  Rapid switching — the Switch()/cancellation pipeline that drives the bottom track list.
    //
    //  A slow load must never write rows belonging to a superseded selection into the list the newer
    //  selection owns. Determinism comes from the gated refresher (a load suspends at its refresh await
    //  and its late completion is forced *after* a switch) plus the CurrentThreadScheduler seam (the
    //  Switch() disposal that cancels the in-flight load runs synchronously on the test thread).
    // ---------------------------------------------------------------------------------------------

    [Fact]
    public void SwitchingMidResolve_DiscardsSupersededLoad_AndShowsOnlyTheNewSelection()
    {
        var (vm, refresher, playlists, _) = CreateEditor(
            ("Home", 0),
            ("A", 2),
            ("B", 1));

        // Setup auto-selects the first playlist and its refresh is released, so nothing is pending.
        var a = playlists["A"];
        var b = playlists["B"];

        // Start loading A — it suspends awaiting A's refresh.
        vm.SelectedPlaylist = a;
        Assert.Equal(1, refresher.PendingCount);
        Assert.Empty(vm.PlaylistTracks);

        // Switch to B before A refreshes. Switch() cancels A's token; B's load starts and suspends.
        vm.SelectedPlaylist = b;
        Assert.Equal(2, refresher.PendingCount); // A's stale refresh + B's refresh

        // Complete A's now-cancelled refresh. The guard must drop it — no foreign row appears.
        refresher.ReleaseNext();
        Assert.Empty(vm.PlaylistTracks);

        // Complete B's refresh. Only B's tracks land.
        refresher.ReleaseNext();
        var row = Assert.Single(vm.PlaylistTracks);
        Assert.Equal(TrackId(b, 0), row.Row.TrackId);

        AssertTracksMatchSelection(vm);
    }

    // Each seed walks an independent trajectory through the switch/resolve operation space. The loop is
    // fully deterministic, so coverage comes from seed diversity rather than raw iteration count — a
    // handful of seeds explores far more than one long run. Fixed seeds keep any failure reproducible.
    [Theory]
    [InlineData(20260614)]
    [InlineData(1)]
    [InlineData(99999)]
    [InlineData(int.MaxValue)]
    public void RapidSwitchingWithInterleavedResolves_NeverCorruptsTheTrackList(int seed)
    {
        var (vm, refresher, playlists, _) = CreateEditor(
            ("Empty", 0),
            ("One", 1),
            ("Few", 3),
            ("Many", 8),
            ("Lots", 15));
        var choices = playlists.Values.ToArray();

        var rng = new Random(seed);

        for (var i = 0; i < 5000; i++)
        {
            // Either switch the selection or release some in-flight resolves — the two operations the
            // real UI interleaves (clicking playlists vs. slow resolves completing).
            if (rng.Next(2) == 0)
            {
                vm.SelectedPlaylist = choices[rng.Next(choices.Length)];
            }
            else if (refresher.PendingCount > 0)
            {
                var toRelease = rng.Next(1, refresher.PendingCount + 1);
                for (var r = 0; r < toRelease; r++)
                {
                    refresher.ReleaseNext();
                }
            }

            // Invariant: whatever rows are visible must be an in-order prefix of the *current*
            // selection's tracks — never a row from a superseded playlist, never out of order.
            AssertTracksArePrefixOfSelection(vm);
        }

        // Drain every outstanding resolve; the current selection's load runs to completion.
        refresher.ReleaseAll();
        AssertTracksMatchSelection(vm);
    }

    // ---------------------------------------------------------------------------------------------
    //  Track reordering (MoveTrack) — the branch-dense drag-and-drop logic, including the index shift
    //  when an item moves downward past its own removed slot.
    // ---------------------------------------------------------------------------------------------

    [Theory]
    // from, target (-1 means dropped into empty space → move to end), insertBefore, and the expected
    // order afterwards expressed as the original row indices.
    [InlineData(0, 2, true, new[]
    {
        1,
        0,
        2,
        3
    })]
    [InlineData(0, 2, false, new[]
    {
        1,
        2,
        0,
        3
    })]
    [InlineData(3, 1, true, new[]
    {
        0,
        3,
        1,
        2
    })]
    [InlineData(1, 3, false, new[]
    {
        0,
        2,
        3,
        1
    })]
    [InlineData(1, -1, false, new[]
    {
        0,
        2,
        3,
        1
    })]
    public void MoveTrack_ReordersTracksAndRequestsSave(int from, int target, bool insertBefore,
        int[] expectedOrder)
    {
        var (vm, refresher, playlists, bus) = CreateEditor(("List", 4));
        refresher.ReleaseAll(); // finish loading the auto-selected playlist's four rows
        var rows = vm.PlaylistTracks.ToList();

        vm.MoveTrack(rows[from], target < 0 ? null : rows[target], insertBefore);

        var expected = expectedOrder.Select(i => rows[i]).ToList();
        Assert.Equal(expected, vm.PlaylistTracks);

        // The new order is carried, reindexed, on a single save command (the reorder no longer mutates a
        // shared entity — it publishes the value).
        var saved = Assert.Single(bus.Published.OfType<SavePlaylistEvent>());
        Assert.Equal(
            expected.Select(r => r.Row.TrackId),
            saved.Playlist.Tracks.OrderBy(t => t.Index).Select(t => t.TrackId));
    }

    [Fact]
    public void MoveTrack_OntoItself_IsANoOpAndDoesNotSave()
    {
        var (vm, refresher, _, bus) = CreateEditor(("List", 3));
        refresher.ReleaseAll();
        var rows = vm.PlaylistTracks.ToList();

        vm.MoveTrack(rows[1], rows[1], true);

        Assert.Equal(rows, vm.PlaylistTracks);
        Assert.Empty(bus.Published.OfType<SavePlaylistEvent>());
    }

    [Fact]
    public void MoveTrack_LastTrackToEnd_IsANoOpAndDoesNotSave()
    {
        var (vm, refresher, _, bus) = CreateEditor(("List", 3));
        refresher.ReleaseAll();
        var rows = vm.PlaylistTracks.ToList();

        // Dropping the last row into empty space leaves it where it is.
        vm.MoveTrack(rows[2], null, false);

        Assert.Equal(rows, vm.PlaylistTracks);
        Assert.Empty(bus.Published.OfType<SavePlaylistEvent>());
    }

    // ---------------------------------------------------------------------------------------------
    //  PlaylistRemovedEvent — removes the playlist and, when it was the selected one, reselects the
    //  previous neighbour (or clears selection when none remain).
    // ---------------------------------------------------------------------------------------------

    [Fact]
    public void PlaylistRemoved_WhenSelectedRemoved_SelectsThePreviousNeighbour()
    {
        var (vm, _, playlists, bus) = CreateEditor(("P0", 0), ("P1", 0), ("P2", 0));
        vm.SelectedPlaylist = playlists["P1"];

        bus.Publish(new PlaylistRemovedEvent(playlists["P1"].Snapshot.Id));

        Assert.Same(playlists["P0"], vm.SelectedPlaylist);
        Assert.DoesNotContain(playlists["P1"], vm.Playlists);
    }

    [Fact]
    public void PlaylistRemoved_WhenFirstSelectedRemoved_SelectsTheNewFirst()
    {
        var (vm, _, playlists, bus) = CreateEditor(("P0", 0), ("P1", 0));
        // P0 is the auto-selected first playlist.

        bus.Publish(new PlaylistRemovedEvent(playlists["P0"].Snapshot.Id));

        Assert.Same(playlists["P1"], vm.SelectedPlaylist);
    }

    [Fact]
    public void PlaylistRemoved_WhenLastPlaylistRemoved_ClearsSelection()
    {
        var (vm, _, playlists, bus) = CreateEditor(("Solo", 0));

        bus.Publish(new PlaylistRemovedEvent(playlists["Solo"].Snapshot.Id));

        Assert.Null(vm.SelectedPlaylist);
        Assert.Empty(vm.Playlists);
    }

    [Fact]
    public void PlaylistRemoved_WhenAnotherPlaylistRemoved_LeavesSelectionUnchanged()
    {
        var (vm, _, playlists, bus) = CreateEditor(("P0", 0), ("P1", 0), ("P2", 0));
        vm.SelectedPlaylist = playlists["P2"];

        bus.Publish(new PlaylistRemovedEvent(playlists["P0"].Snapshot.Id));

        Assert.Same(playlists["P2"], vm.SelectedPlaylist);
        Assert.Equal(2, vm.Playlists.Count);
    }

    // ---------------------------------------------------------------------------------------------
    //  PlaylistUpdatedEvent — when it targets the selected playlist, the editor adopts the refreshed
    //  snapshot (carrying its new concurrency version) and reloads the track list through the same
    //  pipeline as a selection change; an update for any other playlist is ignored.
    // ---------------------------------------------------------------------------------------------

    [Fact]
    public void PlaylistUpdated_ForSelectedPlaylist_AdoptsRefreshedSnapshotAndReloadsTracks()
    {
        var (vm, refresher, playlists, bus) = CreateEditor(("P", 1));
        vm.SelectedPlaylist = playlists["P"];
        refresher.ReleaseAll(); // the original single track is shown
        Assert.Single(vm.PlaylistTracks);

        // A refreshed copy of the same playlist (same Id) with a new version and different tracks —
        // e.g. an external Subsonic change reloaded from the database.
        var entity = new Playlist("P")
        {
            Id = playlists["P"].Snapshot.Id,
            Version = Guid.NewGuid()
        };
        entity.SyncTracks(
        [
            new PlaylistTrack(SharedTestData.Source, Guid.NewGuid().ToString("N")),
            new PlaylistTrack(SharedTestData.Source, Guid.NewGuid().ToString("N"))
        ]);
        var refreshed = PlaylistSnapshot.From(entity);

        bus.Publish(new PlaylistUpdatedEvent(refreshed));
        refresher.ReleaseAll(); // resolve the reloaded tracks

        Assert.Same(refreshed, vm.SelectedPlaylist!.Snapshot); // adopted the new snapshot
        Assert.Equal(refreshed.Version, vm.SelectedPlaylist!.Snapshot.Version);
        Assert.Equal(2, vm.PlaylistTracks.Count); // reloaded from the refreshed copy
        AssertTracksMatchSelection(vm);
    }

    [Fact]
    public void PlaylistUpdated_ForUnselectedPlaylist_IsIgnored()
    {
        var (vm, refresher, playlists, bus) = CreateEditor(("P0", 1), ("P1", 1));
        vm.SelectedPlaylist = playlists["P0"];
        refresher.ReleaseAll();
        var snapshotBefore = vm.SelectedPlaylist!.Snapshot;
        var shownBefore = vm.PlaylistTracks.ToList();

        // The update targets P1, which is not selected.
        var entity = new Playlist("P1")
        {
            Id = playlists["P1"].Snapshot.Id
        };
        entity.SyncTracks([new PlaylistTrack(SharedTestData.Source, Guid.NewGuid().ToString("N"))]);
        bus.Publish(new PlaylistUpdatedEvent(PlaylistSnapshot.From(entity)));

        Assert.Same(snapshotBefore, vm.SelectedPlaylist!.Snapshot); // selection's snapshot untouched
        Assert.Equal(shownBefore, vm.PlaylistTracks); // track list untouched
        Assert.Equal(0, refresher.PendingCount); // no reload was triggered
    }

    private static void AssertTracksArePrefixOfSelection(PlaylistsEditorViewModel vm)
    {
        var expected = ExpectedTrackIds(vm.SelectedPlaylist);
        var actual = vm.PlaylistTracks.Select(t => t.Row.TrackId).ToList();

        Assert.True(actual.Count <= expected.Count,
            $"List has {actual.Count} rows but the selection only has {expected.Count} tracks.");
        Assert.Equal(expected.Take(actual.Count), actual);
    }

    private static void AssertTracksMatchSelection(PlaylistsEditorViewModel vm)
    {
        var expected = ExpectedTrackIds(vm.SelectedPlaylist);
        var actual = vm.PlaylistTracks.Select(t => t.Row.TrackId).ToList();
        Assert.Equal(expected, actual);
    }

    private static List<string> ExpectedTrackIds(PlaylistViewModel? playlist)
    {
        return playlist is null
            ? []
            : playlist.Snapshot.Rows.OrderBy(t => t.Index).Select(t => t.TrackId).ToList();
    }

    private static string TrackId(PlaylistViewModel playlist, int index)
    {
        return playlist.Snapshot.Rows.OrderBy(t => t.Index).ElementAt(index).TrackId;
    }

    // Builds an editor wired to a SyncBus + ImmediateDispatcher and the gated refresher, then publishes the
    // requested playlists. Each (name, trackCount) becomes a playlist with that many rows. The track list
    // loads through the refresh-gated pipeline on CurrentThreadScheduler, so everything is synchronous.
    [Fact]
    public void Launch_auto_selection_does_not_open_the_top_playlist_but_a_user_selection_does()
    {
        var bus = new SyncBus();
        var refresher = Substitute.For<ISmartPlaylistRefresher>();
        refresher.RefreshAsync(Arg.Any<TrackCollectionSnapshot>())
            .Returns(ci => Task.FromResult(ci.Arg<TrackCollectionSnapshot>()));
        var audioMuse = new AudioMuseClient(new AudioMuseSettings(), bus, NullLogger<AudioMuseClient>.Instance);

        var vm = new PlaylistsEditorViewModel(
            bus, NullLogger<PlaylistsEditorViewModel>.Instance, audioMuse, [], [],
            Substitute.For<ISmartPlaylistEditorLauncher>(), refresher,
            p => new PlaylistViewModel(bus, refresher, p),
            new ImmediateDispatcher(), CurrentThreadScheduler.Instance);

        // Put the Playlists tab + editor in the active, expanded, front-panel state where auto-open fires.
        vm.IsSelected = true;
        bus.Publish(new EditorPanelExpandedChangedEvent(true));
        bus.Publish(new SelectedPluginChangedEvent("Playlists"));

        var opened = new List<OpenCollectionEvent>();
        bus.Subscribe<OpenCollectionEvent>(opened.Add);

        // Launch load: the editor auto-selects the first playlist, but the tab must stay on the grid.
        bus.Publish(new PlaylistsAddedEvent(
            [PlaylistSnapshot.From(new Playlist("A")), PlaylistSnapshot.From(new Playlist("B"))]));

        Assert.Empty(opened);

        // A genuine, later user selection opens in the tab as normal.
        vm.SelectedPlaylist = vm.Playlists.Single(p => p.Name == "B");

        Assert.Single(opened);
        Assert.Equal("B", opened[0].Collection.Name);
    }

    private static EditorHarness CreateEditor(params (string name, int trackCount)[] specs)
    {
        var bus = new SyncBus();
        var refresher = new GatedRefresher();
        var audioMuse = new AudioMuseClient(new AudioMuseSettings(), bus, NullLogger<AudioMuseClient>.Instance);

        var vm = new PlaylistsEditorViewModel(
            bus,
            NullLogger<PlaylistsEditorViewModel>.Instance,
            audioMuse,
            [],
            [],
            Substitute.For<ISmartPlaylistEditorLauncher>(),
            refresher,
            p => new PlaylistViewModel(bus, refresher, p),
            new ImmediateDispatcher(),
            CurrentThreadScheduler.Instance);

        var models = specs.Select(spec =>
        {
            var playlist = new Playlist(spec.name);
            playlist.SyncTracks(Enumerable.Range(0, spec.trackCount)
                .Select(i => new PlaylistTrack(SharedTestData.Source, Guid.NewGuid().ToString("N"))
                {
                    Name = $"Track {i}"
                })
                .ToList());
            return playlist;
        }).ToList();

        // PlaylistsAddedEvent auto-selects the first playlist; release its refresh so setup ends with a
        // fully-loaded selection and nothing pending — a clean starting point.
        bus.Publish(new PlaylistsAddedEvent([.. models.Select(PlaylistSnapshot.From)]));
        refresher.ReleaseAll();

        var byName = vm.Playlists.ToDictionary(p => p.Name);
        return new EditorHarness(vm, refresher, byName, bus);
    }

    private sealed record EditorHarness(
        PlaylistsEditorViewModel Vm,
        GatedRefresher Refresher,
        Dictionary<string, PlaylistViewModel> Playlists,
        SyncBus Bus);

    // An ISmartPlaylistRefresher whose refreshes are completed by the test, in FIFO order, instead of
    // returning immediately — the load's one async suspension point. PendingCount exposes how many loads
    // are suspended awaiting their refresh.
    private sealed class GatedRefresher : ISmartPlaylistRefresher
    {
        private readonly Queue<(TaskCompletionSource<TrackCollectionSnapshot> Tcs, TrackCollectionSnapshot Snapshot)> _pending = new();

        public int PendingCount => _pending.Count;

        public Task<TrackCollectionSnapshot> RefreshAsync(TrackCollectionSnapshot playlist)
        {
            // Continuations run inline on the thread that calls SetResult, keeping the pipeline synchronous.
            // The refresh echoes back the snapshot it was given (no smart engine in this harness).
            var tcs = new TaskCompletionSource<TrackCollectionSnapshot>();
            _pending.Enqueue((tcs, playlist));
            return tcs.Task;
        }

        // Completes the oldest suspended refresh; its awaiting load resumes inline. Returns false when none
        // are pending.
        public bool ReleaseNext()
        {
            if (_pending.Count == 0)
            {
                return false;
            }

            var (tcs, snapshot) = _pending.Dequeue();
            tcs.SetResult(snapshot);
            return true;
        }

        public void ReleaseAll()
        {
            while (ReleaseNext())
            {
            }
        }
    }
}