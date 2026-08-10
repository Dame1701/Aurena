// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Windows.Input;
using Aurena.Core.Abstractions;
using Aurena.UI;
using ReactiveUI;

namespace Albums.Plugin.Tracks;

internal class TrackContextActionViewModel : ViewModelBase
{
    public TrackContextActionViewModel(ITrackContextAction action, ITrack track)
    {
        Label = action.Label;
        Command = ReactiveCommand.Create(() => action.Execute(track));
    }

    public string Label { get; }
    public ICommand Command { get; }
}