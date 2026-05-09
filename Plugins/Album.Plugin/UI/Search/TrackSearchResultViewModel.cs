// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Album.Plugin.Data.Models;
using Models = Album.Plugin.Data.Models;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using ReactiveUI;

namespace Album.Plugin.UI.Search;

public class TrackSearchResultViewModel : ReactiveObject
{
    private readonly IMemoryMessageBus _messageBus;

    public TrackSearchResultViewModel(AlbumTrack track, Models.Album album, IMemoryMessageBus messageBus)
    {
        _messageBus = messageBus;
        Track = track;
        TrackName = track.Name ?? Path.GetFileNameWithoutExtension(track.FilePath);
        AlbumName = album.Name;
        Artist = album.Artist;
        Duration = track.Duration;
        Album = album;

        NavigateToAlbumCommand = ReactiveCommand.Create(NavigateToAlbum);
    }

    public AlbumTrack Track { get; }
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
        // These two publishes are safe as sequential fire-and-forget because their handlers
        // touch independent state (track data vs. view type). If a future subscriber to
        // MediaBrowserTrackCollectionChangedEvent also mutates _selectedMediaBrowserView,
        // consolidate both into a single event (see NavigateToPlayingCollectionEvent pattern).
        _messageBus.Publish(new MediaBrowserTrackCollectionChangedEvent(Album, Track.Id));
        _messageBus.Publish(new MediaBrowserViewChangedEvent(MediaBrowserViewType.Tracks));
    }
}