// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;
using Aurena.UI;

namespace Albums.Plugin.Tools.MergeAlbum;

internal record AlbumPickerItem(AlbumId Id, string Name, string Artist, int Year, AlbumIdAndService AlbumIdAndService);