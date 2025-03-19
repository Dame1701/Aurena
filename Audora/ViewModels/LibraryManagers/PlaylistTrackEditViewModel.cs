// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Windows.Input;
using Audora.Core.Models;
using ReactiveUI;

namespace Audora.ViewModels;

public class PlaylistTrackEditViewModel(Track track, ICommand deleteTrackCommand) : ReactiveObject
{
    public string Name => Track.Name;
    
    public TimeSpan Duration => Track.Duration;
    
    public Track Track { get; } = track;
    
    public ICommand DeleteTrackCommand { get; } = deleteTrackCommand;
}