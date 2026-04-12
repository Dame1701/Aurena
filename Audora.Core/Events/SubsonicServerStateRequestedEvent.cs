// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MessagePack;

namespace Audora.Core.Events;

/// <summary>
///     Published by any subscriber that wants to know the current Subsonic server state.
///     The SubsonicHostedService responds by re-publishing a SubsonicServerStateChangedEvent.
/// </summary>
[MessagePackObject(true)]
public sealed record SubsonicServerStateRequestedEvent : AppEvent;
