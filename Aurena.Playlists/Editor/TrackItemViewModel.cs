// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Aurena.Playlists.Models;
using ReactiveUI;

namespace Aurena.Playlists.Editor;

public class TrackItemViewModel : ReactiveObject
{
    public TrackItemViewModel(PlaylistTrack playlistTrack, Action<TrackItemViewModel> onDelete)
    {
        PlaylistTrack = playlistTrack;
        DeleteTrackCommand = ReactiveCommand.Create(() => onDelete(this));
    }

    public string Name => PlaylistTrack.ResolvedTrack?.Name ?? PlaylistTrack.TrackId;

    public TimeSpan Duration => PlaylistTrack.ResolvedTrack?.Duration ?? TimeSpan.Zero;

    public int Index => PlaylistTrack.ResolvedTrack?.Index ?? PlaylistTrack.Index;

    public PlaylistTrack PlaylistTrack { get; }

    public ICommand DeleteTrackCommand { get; }
}