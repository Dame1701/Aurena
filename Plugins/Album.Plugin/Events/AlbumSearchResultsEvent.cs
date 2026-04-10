// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Events;

namespace Album.Plugin.Events;

public sealed record AlbumSearchResultsEvent(List<Models.Album> Albums) : AppEvent;
