// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.TypedIds;
using Audora.UI;

namespace Album.Plugin.Shared;

public record AlbumPickerItem(AlbumId Id, string Name, string Artist, int Year, AlbumIdAndService AlbumIdAndService);
