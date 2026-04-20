// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MessagePack;

namespace Audora.Core.Events;

/// <summary>
///     Published by any subscriber that wants to know the current Remote API state.
///     RemoteApiService responds by re-publishing a RemoteApiStateChangedEvent.
/// </summary>
[MessagePackObject(true)]
public sealed record RemoteApiStateRequestedEvent : AppEvent;
