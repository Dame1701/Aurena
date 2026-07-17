// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------


using System.Collections.Immutable;
using Album.Plugin.Data.Models;
using Aurena.Core.Events;

namespace Album.Plugin.Search;

internal sealed record AlbumSearchResultsEvent(ImmutableArray<AlbumSnapshot> Albums) : AppEvent, IDomainEvent;
