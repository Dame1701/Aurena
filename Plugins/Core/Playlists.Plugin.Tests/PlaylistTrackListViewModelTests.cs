using Aurena.Core;
using Aurena.Core.TypedIds;
using Playlists.Plugin.Events;
using Playlists.Plugin.Data.Models;
using Playlists.Plugin.TrackList;
using Aurena.Testing;
using NSubstitute;

namespace Playlists.Plugin.Tests;

public sealed class PlaylistTrackListViewModelTests
{
    private readonly SyncBus _bus = new();

    private PlaylistTrackListViewModel NewViewModel()
    {
        return new PlaylistTrackListViewModel(_bus, Substitute.For<IAudioPlayService>(), new ImmediateDispatcher());
    }

    private static Playlist PlaylistWithTracks(params TrackId[] trackIds)
    {
        var playlist = new Playlist("Mix");
        for (var i = 0; i < trackIds.Length; i++)
        {
            playlist.PlaylistTracks.Add(new PlaylistTrack("album", trackIds[i].ToString())
            {
                Index = i,
                Name = $"Track {i}"
            });
        }

        return playlist;
    }

    [Fact]
    public void MoveTrack_reindexes_every_track_to_its_new_position()
    {
        // Arrange — A B C D, move A to just after C → expected order B C A D.
        var a = TrackId.Generate();
        var b = TrackId.Generate();
        var c = TrackId.Generate();
        var d = TrackId.Generate();
        var playlist = PlaylistWithTracks(a, b, c, d);

        var vm = NewViewModel();
        vm.ShowCollection(playlist, null);
        var items = vm.Items;

        // Act
        vm.MoveTrack(items[0], items[2], false);

        // Assert — the saved playlist carries the new contiguous indices.
        var saved = Assert.IsType<SavePlaylistEvent>(_bus.Published.Last());
        var indexById = saved.Playlist.PlaylistTracks.ToDictionary(t => t.TrackId, t => t.Index);
        Assert.Equal(0, indexById[b.ToString()]);
        Assert.Equal(1, indexById[c.ToString()]);
        Assert.Equal(2, indexById[a.ToString()]);
        Assert.Equal(3, indexById[d.ToString()]);
    }
}