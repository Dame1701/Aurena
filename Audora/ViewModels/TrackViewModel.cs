// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Audora.Core.Models;
using ReactiveUI;

namespace Audora.ViewModels;

public class TrackViewModel : ReactiveObject
{
    public Track Track { get; }

    public bool ShowDeleteButton => DeleteTrackCommand != null;
    
    public ICommand? DeleteTrackCommand { get; }

    public TrackViewModel(Track track, ICommand? deleteTrackCommand = null)
    {
        Track = track;
        DeleteTrackCommand = deleteTrackCommand;
    }
}