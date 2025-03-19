// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Audora.Core.Models;
using ReactiveUI;

namespace Audora.ViewModels;

public class PlaylistTrackViewModel(Track track, ICommand deleteTrackCommand) : ReactiveObject
{
    public Track Track { get; } = track;
    
    public ICommand DeleteTrackCommand { get; } = deleteTrackCommand;
}