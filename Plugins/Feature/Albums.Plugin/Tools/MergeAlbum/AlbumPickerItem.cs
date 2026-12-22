// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;
using Aurena.UI;

namespace Albums.Plugin.Tools.MergeAlbum;

internal record AlbumPickerItem(AlbumId Id, string Name, string Artist, int Year, AlbumIdAndService AlbumIdAndService);