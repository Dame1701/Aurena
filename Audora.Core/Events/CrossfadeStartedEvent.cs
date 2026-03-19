// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MessagePack;

namespace Audora.Core.Events;

/// <summary>
///     Published by the media engine the moment a crossfade begins (i.e. the next
///     track starts playing and volumes begin ramping).  AudioPlayService listens
///     to this to advance its track index and notify the UI immediately, so the
///     progress bar transitions to the new track from 0:00 without waiting for the
///     crossfade to complete.
/// </summary>
[MessagePackObject(true)]
public sealed record CrossfadeStartedEvent : AppEvent;