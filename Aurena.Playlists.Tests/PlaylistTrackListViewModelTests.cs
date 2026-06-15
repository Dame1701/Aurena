using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.TypedIds;
using Aurena.Playlists.Events;
using Aurena.Playlists.Models;
using Aurena.Playlists.TrackList;
using Aurena.Testing;
using NSubstitute;

namespace Aurena.Playlists.Tests;

public sealed class PlaylistTrackListViewModelTests
{
    private readonly SyncBus _bus = new();

    private PlaylistTrackListViewModel NewViewModel() =>
        new(_bus, Substitute.For<IAudioPlayService>(), new ImmediateDispatcher());

    private static Playlist PlaylistWithTracks(params TrackId[] trackIds)
    {
        var playlist = new Playlist("Mix");
        for (var i = 0; i < trackIds.Length; i++)
        {
            playlist.PlaylistTracks.Add(new PlaylistTrack("album", trackIds[i].ToString())
            {
                Index = i,
                ResolvedTrack = new FakeTrack(trackIds[i])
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
        vm.MoveTrack(items[0], items[2], insertBefore: false);

        // Assert — the saved playlist carries the new contiguous indices.
        var saved = Assert.IsType<SavePlaylistEvent>(_bus.Published.Last());
        var indexById = saved.Playlist.PlaylistTracks.ToDictionary(t => t.TrackId, t => t.Index);
        Assert.Equal(0, indexById[b.ToString()]);
        Assert.Equal(1, indexById[c.ToString()]);
        Assert.Equal(2, indexById[a.ToString()]);
        Assert.Equal(3, indexById[d.ToString()]);
    }

    private sealed class FakeTrack(TrackId id) : ITrack
    {
        public TrackId Id { get; } = id;
        public string SourceId => "album";
        public string Name => "track";
        public int Index => 0;
        public int DiscNumber => 0;
        public TimeSpan Duration => TimeSpan.Zero;
        public string FilePath => string.Empty;
        public int SubsongIndex => 0;
    }
}
