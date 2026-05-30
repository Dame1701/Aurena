// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MessagePack;

namespace Audora.Core.Events;

/// <summary>
///     Published when a track transition has fully completed and the outgoing pipeline has
///     been torn down. AudioPlayService listens to this to pre-load the following track now
///     that the next-track slot is free.
/// </summary>
[MessagePackObject(true)]
public sealed record TransitionCompletedEvent : AppEvent;
