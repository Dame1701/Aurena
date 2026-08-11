// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Windows.Input;
using Aurena.Core.Abstractions;
using Aurena.UI;
using ReactiveUI;

namespace Albums.Plugin.Tracks;

internal class TrackContextActionViewModel(ITrackContextAction action, ITrack track) : ViewModelBase
{

    public string Label { get; } = action.Label;
    public ICommand Command { get; } = ReactiveCommand.Create(() => action.Execute(track));
}