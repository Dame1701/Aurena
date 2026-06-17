// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Data.Models;
using Aurena.UI.Icons;

namespace Album.Plugin.Tracks;

internal interface IAlbumContextAction
{
    string Label { get; }
    IconDescriptor? IconKind { get; }
    bool CanExecute(AlbumContextInfo album);
    void Execute(AlbumContextInfo album);
}