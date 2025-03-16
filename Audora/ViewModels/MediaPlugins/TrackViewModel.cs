// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Audora.Core.Models;
using ReactiveUI;

namespace Audora.ViewModels;

public class TrackViewModel(Track track, ICommand? deleteTrackCommand = null) : ReactiveObject
{
    public Track Track { get; } = track;

    public bool ShowDeleteButton => DeleteTrackCommand != null;
    
    public ICommand? DeleteTrackCommand { get; } = deleteTrackCommand;
}