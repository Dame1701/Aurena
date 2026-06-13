// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.TypedIds;
using Aurena.UI;

namespace Album.Plugin.Shared;

internal record AlbumPickerItem(AlbumId Id, string Name, string Artist, int Year, AlbumIdAndService AlbumIdAndService);