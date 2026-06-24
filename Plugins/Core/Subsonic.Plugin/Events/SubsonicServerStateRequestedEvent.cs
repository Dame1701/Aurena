// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;

namespace Subsonic.Plugin.Events;

// Published by the settings view-model to ask the server for its current state; SubsonicHostedService
// responds by re-publishing a SubsonicServerStateChangedEvent. Domain command — handled within this plugin.
internal sealed record SubsonicServerStateRequestedEvent : AppEvent, IDomainEvent, IAppCommand;
