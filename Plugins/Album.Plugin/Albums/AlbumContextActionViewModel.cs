// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Album.Plugin.Data.Models;
using Album.Plugin.Tracks;
using Material.Icons;
using ReactiveUI;

namespace Album.Plugin.Albums;

internal class AlbumContextActionViewModel : ReactiveObject
{
    public AlbumContextActionViewModel(IAlbumContextAction action, AlbumContextInfo album)
    {
        Label = action.Label;
        IconKind = action.IconKind;
        Command = ReactiveCommand.Create(() => action.Execute(album));
    }

    public string Label { get; }
    public MaterialIconKind? IconKind { get; }
    public ICommand Command { get; }
}