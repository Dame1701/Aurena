using Aurena.Core.Abstractions;
using Aurena.Core.TypedIds;
using Aurena.Playlists.Editor;
using Aurena.Playlists.Models;

namespace Aurena.Playlists.Tests;

// Proves the display path reads straight from a PlaylistTrack's denormalised columns — no ITrackSource,
// no resolution. This is the property that lets the list/editor/remote render a playlist at zero query cost.
public sealed class PlaylistDisplayRenderingTests
{
    private static PlaylistTrack DescribedRow(int trackNumber = 7)
    {
        return new PlaylistTrack("album", TrackId.Generate().ToString())
        {
            Index = 2,
            Name = "War Pigs",
            ArtistName = "Black Sabbath",
            AlbumName = "Paranoid",
            DurationTicks = TimeSpan.FromMinutes(7).Ticks,
            TrackNumber = trackNumber
        };
    }

    [Fact]
    public void TrackItemViewModel_renders_entirely_from_columns()
    {
        var vm = new TrackItemViewModel(DescribedRow(), _ => { });

        Assert.Equal("War Pigs", vm.Name);
        Assert.Equal("Black Sabbath", vm.ArtistName);
        Assert.Equal("Paranoid", vm.AlbumName);
        Assert.Equal("Black Sabbath — Paranoid", vm.Subtitle);
        Assert.Equal(TimeSpan.FromMinutes(7), vm.Duration);
        Assert.Equal("3 (7)", vm.Number); // playlist position 3, album track 7
    }

    [Fact]
    public void TrackItemViewModel_number_omits_bracket_when_album_track_unknown()
    {
        var vm = new TrackItemViewModel(DescribedRow(0), _ => { });

        Assert.Equal("3", vm.Number);
    }

    [Fact]
    public void RowTrack_projects_columns_as_an_IDescribedTrack()
    {
        var row = DescribedRow();

        var track = row.RowTrack;

        Assert.IsAssignableFrom<IDescribedTrack>(track);
        Assert.Equal(row.TrackId, track.Id.ToString());
        Assert.Equal("War Pigs", track.Name);
        Assert.Equal("Paranoid", track.AlbumName);
        Assert.Equal(7, track.Index); // album track number
        Assert.Equal(string.Empty, track.FilePath); // not resolved until playback
    }

    [Fact]
    public void Describing_captures_display_facts_and_filepath_from_a_resolved_track()
    {
        var resolved = new FakeResolvedTrack();

        var row = PlaylistTrack.Describing(resolved);

        Assert.Equal(resolved.Id.ToString(), row.TrackId);
        Assert.Equal("War Pigs", row.Name);
        Assert.Equal("Black Sabbath", row.ArtistName);
        Assert.Equal("Paranoid", row.AlbumName);
        Assert.Equal(4, row.TrackNumber);
        // The known path comes across so a just-added track is immediately playable.
        Assert.Equal("/music/war-pigs.flac", row.RowTrack.FilePath);
    }

    private sealed class FakeResolvedTrack : IDescribedTrack
    {
        public TrackId Id { get; } = TrackId.Generate();
        public string SourceId => "album";
        public string Name => "War Pigs";
        public int Index => 4;
        public int DiscNumber => 1;
        public TimeSpan Duration => TimeSpan.FromMinutes(7);
        public string FilePath => "/music/war-pigs.flac";
        public int SubsongIndex => 0;
        public string AlbumName => "Paranoid";
        public string ArtistName => "Black Sabbath";
    }
}