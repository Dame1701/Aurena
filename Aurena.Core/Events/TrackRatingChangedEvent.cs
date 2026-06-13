// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.TypedIds;
using MessagePack;

namespace Aurena.Core.Events;

[MessagePackObject(true)]
public sealed record TrackRatingChangedEvent(string SourceId, TrackId TrackId, int Rating) : AppEvent;