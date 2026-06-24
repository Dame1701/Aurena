// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;

namespace RemoteWeb.Plugin.Events;

// Published by the settings view-model to ask the server for its current state; RemoteWebService
// responds by re-publishing a RemoteWebStateChangedEvent. Domain command — request to act, handled
// within this plugin.
internal sealed record RemoteWebStateRequestedEvent : AppEvent, IDomainEvent, IAppCommand;
