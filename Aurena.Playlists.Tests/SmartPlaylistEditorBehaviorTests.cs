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

// Behaviour of the playlists editor that is specific to smart playlists: their track list is read-only,
// and they can be snapshotted into an editable static playlist.
public sealed class SmartPlaylistEditorBehaviorTests
{
    private const string SmartDefinition = "{\"Root\":{\"kind\":\"group\",\"Operator\":0,\"Children\":[]}," +
                                           "\"Sorts\":[],\"MaxTracks\":null}";

    private static (PlaylistsEditorViewModel Vm, SyncBus Bus) CreateEditor()
    {
        var bus = new SyncBus();
        var refresher = new StubSmartPlaylistRefresher();
        var audioMuse = new AudioMuseClient(new AudioMuseSettings(), bus, NullLogger<AudioMuseClient>.Instance);
        var vm = new PlaylistsEditorViewModel(
            bus,
            NullLogger<PlaylistsEditorViewModel>.Instance,
            audioMuse,
            [new StubTrackSource()],
            new StubSmartPlaylistEditorLauncher(),
            refresher,
            p => new PlaylistViewModel(bus, refresher, p),
            new ImmediateDispatcher(),
            CurrentThreadScheduler.Instance);
        return (vm, bus);
    }

    private static Playlist SmartPlaylistWithTracks(int trackCount)
    {
        var playlist = new Playlist("My Smart") { DefinitionJson = SmartDefinition };
        playlist.SyncTracks(Enumerable.Range(0, trackCount)
            .Select(i => new PlaylistTrack("album", Guid.NewGuid().ToString("N"))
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
        var (vm, bus) = CreateEditor();
        bus.Publish(new PlaylistAddedEvent(SmartPlaylistWithTracks(2)));

        vm.SelectedPlaylist = vm.Playlists.Single();

        Assert.True(vm.SelectedPlaylist.IsSmart);
        Assert.False(vm.IsSelectedPlaylistEditable);
    }

    [Fact]
    public void Selecting_a_manual_playlist_is_editable()
    {
        var (vm, bus) = CreateEditor();
        bus.Publish(new PlaylistAddedEvent(new Playlist("Manual")));

        vm.SelectedPlaylist = vm.Playlists.Single();

        Assert.True(vm.IsSelectedPlaylistEditable);
    }

    [Fact]
    public void Smart_playlist_track_rows_are_read_only()
    {
        var (vm, bus) = CreateEditor();
        bus.Publish(new PlaylistAddedEvent(SmartPlaylistWithTracks(3)));

        vm.SelectedPlaylist = vm.Playlists.Single();

        Assert.NotEmpty(vm.PlaylistTracks);
        Assert.All(vm.PlaylistTracks, t => Assert.False(t.IsEditable));
    }

    [Fact]
    public void Convert_to_static_publishes_a_manual_snapshot_of_the_tracks()
    {
        var (vm, bus) = CreateEditor();
        bus.Publish(new PlaylistAddedEvent(SmartPlaylistWithTracks(3)));
        vm.SelectedPlaylist = vm.Playlists.Single();

        vm.ConvertToStaticPlaylistCommand.Execute(null);

        var added = bus.Published.OfType<AddPlaylistEvent>().Single();
        Assert.Null(added.Playlist.DefinitionJson); // a static (manual) playlist
        Assert.False(added.Playlist.IsSmart);
        Assert.Equal("My Smart (static)", added.Playlist.Name);
        Assert.Equal(3, added.Playlist.PlaylistTracks.Count);
    }

    [Fact]
    public void Selecting_a_smart_playlist_re_runs_its_query()
    {
        var bus = new SyncBus();
        var refresher = new StubSmartPlaylistRefresher();
        var audioMuse = new AudioMuseClient(new AudioMuseSettings(), bus, NullLogger<AudioMuseClient>.Instance);
        var vm = new PlaylistsEditorViewModel(
            bus,
            NullLogger<PlaylistsEditorViewModel>.Instance,
            audioMuse,
            [new StubTrackSource()],
            new StubSmartPlaylistEditorLauncher(),
            refresher,
            p => new PlaylistViewModel(bus, refresher, p),
            new ImmediateDispatcher(),
            CurrentThreadScheduler.Instance);
        bus.Publish(new PlaylistAddedEvent(SmartPlaylistWithTracks(2)));

        vm.SelectedPlaylist = vm.Playlists.Single();

        // Selecting the smart playlist re-runs its query (refreshes in place) before the track list loads.
        Assert.Contains(refresher.RefreshedPlaylists, p => p.IsSmart);
    }

    [Fact]
    public void Convert_to_static_does_nothing_for_a_manual_playlist()
    {
        var (vm, bus) = CreateEditor();
        bus.Publish(new PlaylistAddedEvent(new Playlist("Manual")));
        vm.SelectedPlaylist = vm.Playlists.Single();

        vm.ConvertToStaticPlaylistCommand.Execute(null);

        Assert.Empty(bus.Published.OfType<AddPlaylistEvent>());
    }

    private sealed class StubTrackSource : ITrackSource
    {
        public string SourceId => "album";

        public Task<ITrack?> ResolveAsync(string trackId)
        {
            return Task.FromResult<ITrack?>(new StubTrack(trackId));
        }
    }

    private sealed class StubTrack(string name) : ITrack
    {
        public TrackId Id { get; } = TrackId.Generate();
        public string SourceId => "album";
        public string Name { get; } = name;
        public int Index => 0;
        public int DiscNumber => 0;
        public TimeSpan Duration => TimeSpan.FromMinutes(1);
        public string FilePath => string.Empty;
        public int SubsongIndex => 0;
    }

    private sealed class StubSmartPlaylistEditorLauncher : ISmartPlaylistEditorLauncher
    {
        public Task<SmartPlaylistEditResult?> LaunchAsync(string name, string? definitionJson)
        {
            return Task.FromResult<SmartPlaylistEditResult?>(null);
        }
    }
}