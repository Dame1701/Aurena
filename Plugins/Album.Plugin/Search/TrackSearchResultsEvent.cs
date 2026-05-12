// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Events;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Search;

public sealed record TrackSearchResult(Models.AlbumTrack Track, Models.Album Album);

public sealed record TrackSearchResultsEvent(List<TrackSearchResult> Results) : AppEvent;