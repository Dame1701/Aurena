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

    // Where this entry sits in the album menu, ascending, interleaved with the album's own static items (see
    // AlbumContextMenuButton). Merge ~40, Fix durations ~60; the static items take 20/30/50 and Locate 100.
    int Order { get; }

    bool CanExecute(AlbumContextInfo album);
    void Execute(AlbumContextInfo album);
}