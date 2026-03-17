// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MessagePack;

namespace Audora.Core.Events;

/// <summary>
/// Published by the media engine when a crossfade has completed and the next
/// track is now the active track. AudioPlayService listens to this to advance
/// its track index without re-loading the (already playing) track.
/// </summary>
[MessagePackObject(keyAsPropertyName: true)]
public sealed record CrossfadeTrackAdvancedEvent : AppEvent;
