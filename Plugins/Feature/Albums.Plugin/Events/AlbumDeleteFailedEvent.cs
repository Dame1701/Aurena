// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.Core.TypedIds;

namespace Albums.Plugin.Events;

internal sealed record AlbumDeleteFailedEvent(AlbumId Id, string Message) : AppEvent, IDomainEvent;