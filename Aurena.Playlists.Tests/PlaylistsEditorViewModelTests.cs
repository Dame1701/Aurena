using System.Reactive.Concurrency;
using Aurena.Core.Abstractions;
using Aurena.Core.Configuration;
using Aurena.Core.TypedIds;
using Aurena.Playlists.AudioMuse;
using Aurena.Playlists.Editor;
using Aurena.Playlists.Events;
using Aurena.Playlists.Models;
using Aurena.Playlists.SmartPlaylists;
using Aurena.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aurena.Playlists.Tests;

// Tests for PlaylistsEditorViewModel. Every test builds the view model through CreateEditor, which wires
// it to a deterministic SyncBus (inline dispatch) + ImmediateDispatcher + CurrentThreadScheduler, so the
// event handlers and the track-load pipeline (including its Switch()/cancellation) all run synchronously
// on the test thread. Track resolves are gated (GatedTrackSource) so a load can be suspended exactly at
// its await and completed on demand — the lever the rapid-switching tests use to force interleavings.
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
    //  A slow ITrack resolve must never write rows belonging to a superseded selection into the list
    //  the newer selection owns. Determinism comes from the gated source (a load suspends at its await
    //  and its late completion is forced *after* a switch) plus the CurrentThreadScheduler seam (the
    //  Switch() disposal that cancels the in-flight load runs synchronously on the test thread).
    // ---------------------------------------------------------------------------------------------

    [Fact]
    public void SwitchingMidResolve_DiscardsSupersededLoad_AndShowsOnlyTheNewSelection()
    {
        var (vm, source, playlists, _) = CreateEditor(
            ("Home", 0),
            ("A", 2),
            ("B", 1));

        // Setup auto-selects the first (empty) playlist, so nothing is pending.
        var a = playlists["A"];
        var b = playlists["B"];

        // Start loading A — it suspends awaiting A's first track resolve.
        vm.SelectedPlaylist = a;
        Assert.Equal(1, source.PendingCount);
        Assert.Empty(vm.PlaylistTracks);

        // Switch to B before A resolves. Switch() cancels A's token; B's load starts and suspends.
        vm.SelectedPlaylist = b;
        Assert.Equal(2, source.PendingCount); // A's stale resolve + B's first resolve

        // Complete A's now-cancelled resolve. The guard must drop it — no foreign row appears.
        source.ReleaseNext();
        Assert.Empty(vm.PlaylistTracks);

        // Complete B's resolve. Only B's track lands.
        source.ReleaseNext();
        var row = Assert.Single(vm.PlaylistTracks);
        Assert.Equal(TrackId(b, 0), row.PlaylistTrack.TrackId);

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
        var (vm, source, playlists, _) = CreateEditor(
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
            else if (source.PendingCount > 0)
            {
                var toRelease = rng.Next(1, source.PendingCount + 1);
                for (var r = 0; r < toRelease; r++)
                {
                    source.ReleaseNext();
                }
            }

            // Invariant: whatever rows are visible must be an in-order prefix of the *current*
            // selection's tracks — never a row from a superseded playlist, never out of order.
            AssertTracksArePrefixOfSelection(vm);
        }

        // Drain every outstanding resolve; the current selection's load runs to completion.
        source.ReleaseAll();
        AssertTracksMatchSelection(vm);
    }

    // ---------------------------------------------------------------------------------------------
    //  Track reordering (MoveTrack) — the branch-dense drag-and-drop logic, including the index shift
    //  when an item moves downward past its own removed slot.
    // ---------------------------------------------------------------------------------------------

    [Theory]
    // from, target (-1 means dropped into empty space → move to end), insertBefore, and the expected
    // order afterwards expressed as the original row indices.
    [InlineData(0, 2, true, new[] { 1, 0, 2, 3 })]
    [InlineData(0, 2, false, new[] { 1, 2, 0, 3 })]
    [InlineData(3, 1, true, new[] { 0, 3, 1, 2 })]
    [InlineData(1, 3, false, new[] { 0, 2, 3, 1 })]
    [InlineData(1, -1, false, new[] { 0, 2, 3, 1 })]
    public void MoveTrack_ReordersTracksAndRequestsSave(int from, int target, bool insertBefore,
        int[] expectedOrder)
    {
        var (vm, source, playlists, bus) = CreateEditor(("List", 4));
        source.ReleaseAll(); // finish loading the auto-selected playlist's four rows
        var rows = vm.PlaylistTracks.ToList();

        vm.MoveTrack(rows[from], target < 0 ? null : rows[target], insertBefore);

        var expected = expectedOrder.Select(i => rows[i]).ToList();
        Assert.Equal(expected, vm.PlaylistTracks);

        // The new order is pushed through to the model (reindexed) and a single save is requested.
        Assert.Equal(
            expected.Select(r => r.PlaylistTrack.TrackId),
            playlists["List"].Playlist.PlaylistTracks.OrderBy(t => t.Index).Select(t => t.TrackId));
        Assert.Single(bus.Published.OfType<SavePlaylistEvent>());
    }

    [Fact]
    public void MoveTrack_OntoItself_IsANoOpAndDoesNotSave()
    {
        var (vm, source, _, bus) = CreateEditor(("List", 3));
        source.ReleaseAll();
        var rows = vm.PlaylistTracks.ToList();

        vm.MoveTrack(rows[1], rows[1], insertBefore: true);

        Assert.Equal(rows, vm.PlaylistTracks);
        Assert.Empty(bus.Published.OfType<SavePlaylistEvent>());
    }

    [Fact]
    public void MoveTrack_LastTrackToEnd_IsANoOpAndDoesNotSave()
    {
        var (vm, source, _, bus) = CreateEditor(("List", 3));
        source.ReleaseAll();
        var rows = vm.PlaylistTracks.ToList();

        // Dropping the last row into empty space leaves it where it is.
        vm.MoveTrack(rows[2], null, insertBefore: false);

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

        bus.Publish(new PlaylistRemovedEvent(playlists["P1"].Playlist.Id));

        Assert.Same(playlists["P0"], vm.SelectedPlaylist);
        Assert.DoesNotContain(playlists["P1"], vm.Playlists);
    }

    [Fact]
    public void PlaylistRemoved_WhenFirstSelectedRemoved_SelectsTheNewFirst()
    {
        var (vm, _, playlists, bus) = CreateEditor(("P0", 0), ("P1", 0));
        // P0 is the auto-selected first playlist.

        bus.Publish(new PlaylistRemovedEvent(playlists["P0"].Playlist.Id));

        Assert.Same(playlists["P1"], vm.SelectedPlaylist);
    }

    [Fact]
    public void PlaylistRemoved_WhenLastPlaylistRemoved_ClearsSelection()
    {
        var (vm, _, playlists, bus) = CreateEditor(("Solo", 0));

        bus.Publish(new PlaylistRemovedEvent(playlists["Solo"].Playlist.Id));

        Assert.Null(vm.SelectedPlaylist);
        Assert.Empty(vm.Playlists);
    }

    [Fact]
    public void PlaylistRemoved_WhenAnotherPlaylistRemoved_LeavesSelectionUnchanged()
    {
        var (vm, _, playlists, bus) = CreateEditor(("P0", 0), ("P1", 0), ("P2", 0));
        vm.SelectedPlaylist = playlists["P2"];

        bus.Publish(new PlaylistRemovedEvent(playlists["P0"].Playlist.Id));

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
        var (vm, source, playlists, bus) = CreateEditor(("P", 1));
        vm.SelectedPlaylist = playlists["P"];
        source.ReleaseAll(); // the original single track is shown
        Assert.Single(vm.PlaylistTracks);

        // A refreshed copy of the same playlist (same Id) with a new version and different tracks —
        // e.g. an external Subsonic change reloaded from the database.
        var refreshed = new Playlist("P") { Id = playlists["P"].Playlist.Id, Version = Guid.NewGuid() };
        refreshed.SyncTracks(
        [
            new PlaylistTrack("album", Guid.NewGuid().ToString("N")),
            new PlaylistTrack("album", Guid.NewGuid().ToString("N"))
        ]);

        bus.Publish(new PlaylistUpdatedEvent(refreshed));
        source.ReleaseAll(); // resolve the reloaded tracks

        Assert.Same(refreshed, vm.SelectedPlaylist!.Playlist);          // adopted the new snapshot
        Assert.Equal(refreshed.Version, vm.SelectedPlaylist!.Playlist.Version);
        Assert.Equal(2, vm.PlaylistTracks.Count);                       // reloaded from the refreshed copy
        AssertTracksMatchSelection(vm);
    }

    [Fact]
    public void PlaylistUpdated_ForUnselectedPlaylist_IsIgnored()
    {
        var (vm, source, playlists, bus) = CreateEditor(("P0", 1), ("P1", 1));
        vm.SelectedPlaylist = playlists["P0"];
        source.ReleaseAll();
        var snapshotBefore = vm.SelectedPlaylist!.Playlist;
        var shownBefore = vm.PlaylistTracks.ToList();

        // The update targets P1, which is not selected.
        var refreshed = new Playlist("P1") { Id = playlists["P1"].Playlist.Id };
        refreshed.SyncTracks([new PlaylistTrack("album", Guid.NewGuid().ToString("N"))]);
        bus.Publish(new PlaylistUpdatedEvent(refreshed));

        Assert.Same(snapshotBefore, vm.SelectedPlaylist!.Playlist); // selection's snapshot untouched
        Assert.Equal(shownBefore, vm.PlaylistTracks);               // track list untouched
        Assert.Equal(0, source.PendingCount);                       // no reload was triggered
    }

    private static void AssertTracksArePrefixOfSelection(PlaylistsEditorViewModel vm)
    {
        var expected = ExpectedTrackIds(vm.SelectedPlaylist);
        var actual = vm.PlaylistTracks.Select(t => t.PlaylistTrack.TrackId).ToList();

        Assert.True(actual.Count <= expected.Count,
            $"List has {actual.Count} rows but the selection only has {expected.Count} tracks.");
        Assert.Equal(expected.Take(actual.Count), actual);
    }

    private static void AssertTracksMatchSelection(PlaylistsEditorViewModel vm)
    {
        var expected = ExpectedTrackIds(vm.SelectedPlaylist);
        var actual = vm.PlaylistTracks.Select(t => t.PlaylistTrack.TrackId).ToList();
        Assert.Equal(expected, actual);
    }

    private static List<string> ExpectedTrackIds(PlaylistViewModel? playlist)
    {
        return playlist is null
            ? []
            : playlist.Playlist.PlaylistTracks.OrderBy(t => t.Index).Select(t => t.TrackId).ToList();
    }

    private static string TrackId(PlaylistViewModel playlist, int index)
    {
        return playlist.Playlist.PlaylistTracks.OrderBy(t => t.Index).ElementAt(index).TrackId;
    }

    private sealed record EditorHarness(
        PlaylistsEditorViewModel Vm,
        GatedTrackSource Source,
        Dictionary<string, PlaylistViewModel> Playlists,
        SyncBus Bus);

    // Builds an editor wired to a SyncBus + ImmediateDispatcher and the gated source, then publishes the
    // requested playlists. Each (name, trackCount) becomes a playlist whose tracks resolve through the
    // gated source. The pipeline runs on CurrentThreadScheduler so everything is synchronous.
    private static EditorHarness CreateEditor(params (string name, int trackCount)[] specs)
    {
        var bus = new SyncBus();
        var source = new GatedTrackSource("album");
        var audioMuse = new AudioMuseClient(new AudioMuseSettings(), bus, NullLogger<AudioMuseClient>.Instance);

        var vm = new PlaylistsEditorViewModel(
            bus,
            NullLogger<PlaylistsEditorViewModel>.Instance,
            audioMuse,
            [source],
            new StubSmartPlaylistEditorLauncher(),
            new StubSmartPlaylistRefresher(),
            new ImmediateDispatcher(),
            CurrentThreadScheduler.Instance);

        var models = specs.Select(spec =>
        {
            var playlist = new Playlist(spec.name);
            playlist.SyncTracks(Enumerable.Range(0, spec.trackCount)
                .Select(_ => new PlaylistTrack(source.SourceId, Guid.NewGuid().ToString("N")))
                .ToList());
            return playlist;
        }).ToList();

        // PlaylistsAddedEvent auto-selects the first playlist (here the empty one), so its load finishes
        // immediately with nothing pending — a clean starting point.
        bus.Publish(new PlaylistsAddedEvent(models));

        var byName = vm.Playlists.ToDictionary(p => p.Playlist.Name);
        return new EditorHarness(vm, source, byName, bus);
    }

    // An ITrackSource whose resolves are completed by the test, in FIFO order, instead of returning
    // immediately. PendingCount exposes how many loads are suspended awaiting a resolve.
    private sealed class GatedTrackSource(string sourceId) : ITrackSource
    {
        private readonly Queue<(string trackId, TaskCompletionSource<ITrack?> tcs)> _pending = new();

        public string SourceId { get; } = sourceId;

        public int PendingCount => _pending.Count;

        public Task<ITrack?> ResolveAsync(string trackId)
        {
            var tcs = new TaskCompletionSource<ITrack?>();
            _pending.Enqueue((trackId, tcs));
            return tcs.Task;
        }

        // Completes the oldest suspended resolve; its awaiting load resumes inline. Returns false when
        // none are pending.
        public bool ReleaseNext()
        {
            if (_pending.Count == 0)
            {
                return false;
            }

            var (trackId, tcs) = _pending.Dequeue();
            tcs.SetResult(new FakeTrack(trackId));
            return true;
        }

        // Drains to quiescence. A resumed load may enqueue its next resolve, so this keeps going until
        // no load is left waiting.
        public void ReleaseAll()
        {
            while (ReleaseNext())
            {
            }
        }
    }

    private sealed record FakeTrack(string Name) : ITrack
    {
        public TrackId Id => default;
        public string SourceId => "album";
        public int Index => 0;
        public int DiscNumber => 0;
        public TimeSpan Duration => TimeSpan.Zero;
        public string FilePath => string.Empty;
        public int SubsongIndex => 0;
    }

    // The editor tests don't exercise the smart-playlist dialog; this stub satisfies the dependency.
    private sealed class StubSmartPlaylistEditorLauncher : ISmartPlaylistEditorLauncher
    {
        public Task<SmartPlaylistEditResult?> LaunchAsync(string name, string? definitionJson) =>
            Task.FromResult<SmartPlaylistEditResult?>(null);
    }
}
