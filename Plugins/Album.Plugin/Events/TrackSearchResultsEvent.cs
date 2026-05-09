// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Data.Models;
using Models = Album.Plugin.Data.Models;
using Audora.Core.Events;

namespace Album.Plugin.Events;

public sealed record TrackSearchResult(AlbumTrack Track, Models.Album Album);

public sealed record TrackSearchResultsEvent(List<TrackSearchResult> Results) : AppEvent;