// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MessagePack;

namespace Audora.Core.Events;

/// <summary>
///     Published by the media engine when the current stream ends and there is no prerolled
///     next track to transition to. AudioPlayService decides what to do (repeat the track or
///     stop) — the engine itself stays ignorant of play modes and queues.
/// </summary>
[MessagePackObject(true)]
public sealed record PlaybackEndedEvent : AppEvent;
