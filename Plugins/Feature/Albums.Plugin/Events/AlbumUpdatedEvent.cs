// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Events;

internal sealed record AlbumUpdatedEvent(Models.AlbumSnapshot Album) : AppEvent, IDomainEvent;