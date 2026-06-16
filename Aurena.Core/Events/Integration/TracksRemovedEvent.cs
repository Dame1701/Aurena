// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Immutable;
using Aurena.Core.TypedIds;

namespace Aurena.Core.Events;

public sealed record TracksRemovedEvent(ImmutableArray<TrackId> TrackIds) : AppEvent, IIntegrationEvent;