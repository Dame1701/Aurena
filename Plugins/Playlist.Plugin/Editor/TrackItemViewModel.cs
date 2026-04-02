// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Playlist.Plugin.Models;
using ReactiveUI;

namespace Playlist.Plugin.Editor;

public class TrackItemViewModel : ReactiveObject
{
    public TrackItemViewModel(PlaylistTrack playlistTrack, Action<TrackItemViewModel> onDelete)
    {
        PlaylistTrack = playlistTrack;
        DeleteTrackCommand = ReactiveCommand.Create(() => onDelete(this));
    }

    public string Name => PlaylistTrack.Track.Name;

    public TimeSpan Duration => PlaylistTrack.Track.Duration;

    public int Index => PlaylistTrack.Track.Index;

    public PlaylistTrack PlaylistTrack { get; }

    public ICommand DeleteTrackCommand { get; }
}