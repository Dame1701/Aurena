// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Album.Plugin.Data.Models;
using Album.Plugin.Tracks;
using Material.Icons;
using ReactiveUI;

namespace Album.Plugin.Albums;

internal class AlbumContextActionViewModel(IAlbumContextAction action, AlbumContextInfo album) : ReactiveObject
{
    public string Label { get; } = action.Label;
    public MaterialIconKind? IconKind { get; } = action.IconKind;
    public ICommand Command { get; } = ReactiveCommand.Create(() => action.Execute(album));
}