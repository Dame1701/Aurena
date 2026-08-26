// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Windows.Input;
using Aurena.UI.Icons;
using ReactiveUI;

namespace Aurena.UI.TrackList;

// One menu entry bound in a track row's context menu: the contributed action's label, its optional icon, and a
// command that runs it against the row's captured context. Shared by every details track list (album, playlist,
// retro) so the row-menu rendering is identical across plugins — a list builds these via TrackContextActions.
public sealed class TrackContextActionViewModel : ReactiveObject
{
    public TrackContextActionViewModel(ITrackContextAction action, TrackActionContext context)
    {
        Label = action.Label;
        IconKind = action.IconKind;
        Command = ReactiveCommand.Create(() => action.Execute(context));
    }

    public string Label { get; }

    public IconDescriptor? IconKind { get; }

    public ICommand Command { get; }
}