// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------


namespace Aurena.Core.Events;

/// <summary>
///     Published by any subscriber that wants to know the current Subsonic server state.
///     The SubsonicHostedService responds by re-publishing a SubsonicServerStateChangedEvent.
/// </summary>
public sealed record SubsonicServerStateRequestedEvent : AppEvent, IIntegrationEvent, IAppCommand;