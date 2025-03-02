// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MusicPlayer.Core.Models;
using ReactiveUI;

namespace MusicPlayer.ViewModels;

public class TrackViewModel(Track track) : ReactiveObject
{
    public Track Track { get; } = track;
}