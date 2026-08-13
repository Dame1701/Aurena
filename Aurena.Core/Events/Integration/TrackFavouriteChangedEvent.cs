// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Core.Events;

public sealed record TrackFavouriteChangedEvent(SourceId SourceId, TrackId TrackId, bool IsFavourite)
    : AppEvent, IIntegrationEvent;
