// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------


using Aurena.Core.Events;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Search;

internal sealed record AlbumSearchResultsEvent(List<Models.Album> Albums) : AppEvent, IDomainEvent;