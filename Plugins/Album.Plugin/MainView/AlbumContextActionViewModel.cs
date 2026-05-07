// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Audora.Core.Models;
using Audora.UI;
using Material.Icons;
using ReactiveUI;

namespace Album.Plugin;

public class AlbumContextActionViewModel : ReactiveObject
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