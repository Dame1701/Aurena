using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.Core.Services;
using Audora.Core.TypedIds;
using Audora.Services;
using NSubstitute;

namespace Audora.Tests.Services;

public class AlbumPlayServiceTests
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly IMediaLibrary _mediaLibrary;
    private readonly AlbumPlayService _albumPlayService;

    /*
    public AlbumPlayServiceTests()
    {
        _messageBus = Substitute.For<IMemoryMessageBus>();
        _mediaLibrary = Substitute.For<IMediaLibrary>();
        _albumPlayService = new AlbumPlayService(_messageBus, _mediaLibrary);
    }

    [Fact]
    public void ChangeSelectedAlbum_ShouldChangeAlbumAndPublishEvent()
    {
        // Arrange
        var album = new Album("SomeAlbum", "SomeArtist", 1, 2024, "SomeDirectory")
        {
            Tracks =
            [
                new Track("SomeTrack1") { Index = 0 },
                new Track("SomeTrack2") { Index = 1 },
            ]
        };
        _mediaLibrary.Albums.Returns([album]);

        // Act
        _albumPlayService.ChangeSelectedAlbum(album.Id);

        // Assert
        Assert.Equal(album.Id, _albumPlayService.SelectedAlbum?.Id);
        Assert.Equal(2, _albumPlayService.Tracks.Count);
        Assert.Equal(0, _albumPlayService.Tracks[0].Track.Index);
        Assert.Equal(1, _albumPlayService.Tracks[1].Track.Index);
        _messageBus.Received(1).Publish(Arg.Is<AlbumChangedEvent>(e => e.AlbumId == album.Id));
    }

    [Fact]
    public void ChangeSelectedAlbum_ShouldClearTracksIfAlbumIsNotFound()
    {
        // Arrange
        var albumId = AlbumId.Generate();
        _mediaLibrary.Albums.Returns([]);

        // Act
        _albumPlayService.ChangeSelectedAlbum(albumId);

        // Assert
        Assert.Null(_albumPlayService.SelectedAlbum);
        Assert.Empty(_albumPlayService.Tracks);
    }

    [Fact]
    public void GetPreviousTrack_ShouldReturnPreviousTrack()
    {
        // Arrange
        var album = new Album("SomeAlbum", "SomeArtist", 1, 2024, "SomeDirectory")
        {
            Tracks =
            [
                new Track("SomeTrack1") { Index = 0 },
                new Track("SomeTrack2") { Index = 1 },
            ]
        };
        _mediaLibrary.Albums.Returns([album]);
        _albumPlayService.ChangeSelectedAlbum(album.Id);
        _albumPlayService.SetSelectedTrack(_albumPlayService.Tracks[1]);

        // Act
        var previousTrack = _albumPlayService.SkipPreviousTrack();

        // Assert
        Assert.Equal(0, previousTrack?.Track.Index);
    }

    [Fact]
    public void GetPreviousTrack_ShouldLoopToLastTrackWhenAtFirstTrack()
    {
        // Arrange
        var album = new Album("SomeAlbum", "SomeArtist", 1, 2024, "SomeDirectory")
        {
            Tracks =
            [
                new Track("SomeTrack1") { Index = 0 },
                new Track("SomeTrack2") { Index = 1 },
            ]
        };
        _mediaLibrary.Albums.Returns([album]);
        _albumPlayService.ChangeSelectedAlbum(album.Id);
        _albumPlayService.SetSelectedTrack(_albumPlayService.Tracks[0]);

        // Act
        var previousTrack = _albumPlayService.SkipPreviousTrack();

        // Assert
        Assert.Equal(1, previousTrack?.Track.Index);
    }

    [Fact]
    public void GetNextTrack_ShouldReturnNextTrack()
    {
        // Arrange
        var album = new Album("SomeAlbum", "SomeArtist", 1, 2024, "SomeDirectory")
        {
            Tracks =
            [
                new Track("SomeTrack1") { Index = 0 },
                new Track("SomeTrack2") { Index = 1 },
            ]
        };
        _mediaLibrary.Albums.Returns([album]);
        _albumPlayService.ChangeSelectedAlbum(album.Id);
        _albumPlayService.SetSelectedTrack(_albumPlayService.Tracks[0]);

        // Act
        var nextTrack = _albumPlayService.SkipNextTrack();

        // Assert
        Assert.Equal(1, nextTrack?.Track.Index);
    }

    [Fact]
    public void GetNextTrack_ShouldLoopToFirstTrackWhenAtLastTrack()
    {
        // Arrange
        var album = new Album("SomeAlbum", "SomeArtist", 1, 2024, "SomeDirectory")
        {
            Tracks =
            [
                new Track("SomeTrack1") { Index = 0 },
                new Track("SomeTrack2") { Index = 1 },
            ]
        };
        _mediaLibrary.Albums.Returns([album]);
        _albumPlayService.ChangeSelectedAlbum(album.Id);
        _albumPlayService.SetSelectedTrack(_albumPlayService.Tracks[1]);

        // Act
        var nextTrack = _albumPlayService.SkipNextTrack();

        // Assert
        Assert.Equal(0, nextTrack?.Track.Index);
    }

    [Fact]
    public void SelectedTrack_Setting_ShouldPublishTrackChangedEvent()
    {
        // Arrange
        var album = new Album("SomeAlbum", "SomeArtist", 1, 2024, "SomeDirectory")
        {
            Tracks =
            [
                new Track("SomeTrack1") { Index = 0 }
            ]
        };
        _mediaLibrary.Albums.Returns([album]);
        _albumPlayService.ChangeSelectedAlbum(album.Id);

        // Act
        var track = _albumPlayService.Tracks[0];
        _albumPlayService.SetSelectedTrack(track);

        // Assert
        _messageBus.Received(1).Publish(Arg.Is<TrackChangedEvent>(e => e.NewTrack == track.Track));
    }*/
}