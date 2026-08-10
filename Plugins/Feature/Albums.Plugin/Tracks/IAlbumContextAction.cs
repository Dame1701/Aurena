// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Models;
using Aurena.UI.Icons;

namespace Albums.Plugin.Tracks;

internal interface IAlbumContextAction
{
    string Label { get; }
    IconDescriptor? IconKind { get; }
    bool CanExecute(AlbumContextInfo album);
    void Execute(AlbumContextInfo album);
}