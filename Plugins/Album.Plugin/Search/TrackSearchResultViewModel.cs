// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using ReactiveUI;

namespace Album.Plugin.Search;

public class TrackSearchResultViewModel : ReactiveObject
{
    private readonly IMemoryMessageBus _messageBus;

    public TrackSearchResultViewModel(Track track, Models.Album album, IMemoryMessageBus messageBus)
    {
        _messageBus = messageBus;
        Track = track;
        TrackName = track.Name ?? System.IO.Path.GetFileNameWithoutExtension(track.FilePath);
        AlbumName = album.Name;
        Artist = album.Artist;
        Duration = track.Duration;
        Album = album;

        NavigateToAlbumCommand = ReactiveCommand.Create(NavigateToAlbum);
    }

    public Track Track { get; }
    public string TrackName { get; }
    public string AlbumName { get; }
    public string Artist { get; }
    public TimeSpan Duration { get; }
    public Models.Album Album { get; }

    public ICommand NavigateToAlbumCommand { get; }

    public string DurationFormatted => Duration == TimeSpan.Zero
        ? string.Empty
        : Duration.Hours > 0
            ? Duration.ToString(@"h\:mm\:ss")
            : Duration.ToString(@"m\:ss");

    private void NavigateToAlbum()
    {
        _messageBus.Publish(new MediaBrowserTrackCollectionChangedEvent(Album, Track.Id));
        _messageBus.Publish(new MediaBrowserViewChangedEvent(MediaBrowserViewType.Tracks));
    }
}
