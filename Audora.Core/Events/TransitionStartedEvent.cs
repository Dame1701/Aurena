// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MessagePack;

namespace Audora.Core.Events;

/// <summary>
///     Published the moment a track transition begins — the next track starts playing and
///     the swap from the outgoing pipeline begins. Fired for every advance, faded or instant.
///     <see cref="FadeSeconds" /> is the crossfade duration (0 for a gapless instant swap).
///     AudioPlayService listens to advance its track index and notify the UI immediately, so
///     the progress bar transitions to the new track from 0:00 right as the transition begins.
/// </summary>
[MessagePackObject(true)]
public sealed record TransitionStartedEvent(double FadeSeconds) : AppEvent;
