// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Audora.Core.Abstractions;
using Audora.UI;
using ReactiveUI;

namespace Album.Plugin.UI.Tracks;

public class TrackContextActionViewModel : ReactiveObject
{
    public TrackContextActionViewModel(ITrackContextAction action, ITrack track)
    {
        Label = action.Label;
        Command = ReactiveCommand.Create(() => action.Execute(track));
    }

    public string Label { get; }
    public ICommand Command { get; }
}