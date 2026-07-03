// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.UI;
using System.Windows.Input;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using ReactiveUI;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Search;

internal class TrackSearchResultViewModel : ViewModelBase
{
    private readonly IMemoryMessageBus _messageBus;

    public TrackSearchResultViewModel(Models.AlbumTrack track, Models.Album album, IMemoryMessageBus messageBus)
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

    public Models.AlbumTrack Track { get; }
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
        // Open the (track-less) summary focused on this track; the host opens it instantly and the
        // detail hydrates the tracks on demand, then selects the focused one.
        _messageBus.Publish(new OpenCollectionEvent(Album, Track.Id));
    }
}