// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------


using Aurena.Core.Events;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Events;

internal sealed record AlbumUpdatedEvent(Models.AlbumSnapshot Album) : AppEvent, IDomainEvent;