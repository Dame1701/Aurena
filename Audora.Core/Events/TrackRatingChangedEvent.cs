// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.TypedIds;
using MessagePack;

namespace Audora.Core.Events;

[MessagePackObject(true)]
public sealed record TrackRatingChangedEvent(string SourceId, TrackId TrackId, int Rating) : AppEvent;
