// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MessagePack;

namespace Audora.Core.Events;

/// <summary>
/// Published by the media engine when a crossfade has fully completed and the
/// old pipeline has been torn down.  AudioPlayService listens to this to
/// pre-load the next-next track now that the pipeline slot is free.
/// </summary>
[MessagePackObject(keyAsPropertyName: true)]
public sealed record CrossfadeTrackAdvancedEvent : AppEvent;
