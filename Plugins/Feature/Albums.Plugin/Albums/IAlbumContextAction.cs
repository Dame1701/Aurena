// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Icons;

namespace Albums.Plugin.Albums;

internal interface IAlbumContextAction
{
    string Label { get; }
    IconDescriptor? IconKind { get; }

    // Where this entry sits in the album menu, ascending, interleaved with the album's own static items (see
    // AlbumContextMenuButton).
    int Order { get; }

    bool CanExecute(AlbumContextInfo album);
    void Execute(AlbumContextInfo album);
}