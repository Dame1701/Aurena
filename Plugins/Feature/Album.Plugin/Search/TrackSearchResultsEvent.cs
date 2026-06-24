// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Search;

internal sealed record TrackSearchResult(Models.AlbumTrack Track, Models.Album Album);

internal sealed record TrackSearchResultsEvent(List<TrackSearchResult> Results) : AppEvent, IDomainEvent;