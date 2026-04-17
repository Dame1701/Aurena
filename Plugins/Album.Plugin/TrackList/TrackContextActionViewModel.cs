// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Audora.Core.Models;
using Audora.UI;
using ReactiveUI;

namespace Album.Plugin.TrackList;

public class TrackContextActionViewModel : ReactiveObject
{
    public TrackContextActionViewModel(ITrackContextAction action, Track track)
    {
        Label = action.Label;
        Command = ReactiveCommand.Create(() => action.Execute(track));
    }

    public string Label { get; }
    public ICommand Command { get; }
}