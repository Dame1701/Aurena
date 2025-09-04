// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Windows.Input;
using Audora.Core.Models;
using ReactiveUI;

namespace Audora.Controls.Editors;

public class PlaylistTrackEditViewModel(PlaylistTrack playlistTrack, ICommand deleteTrackCommand) : ReactiveObject
{
    public string Name => PlaylistTrack.Track.Name;
    
    public TimeSpan Duration => PlaylistTrack.Track.Duration;
    
    public int Index => PlaylistTrack.Track.Index;
    
    public PlaylistTrack PlaylistTrack { get; } = playlistTrack;
    
    public ICommand DeleteTrackCommand { get; } = deleteTrackCommand;
}