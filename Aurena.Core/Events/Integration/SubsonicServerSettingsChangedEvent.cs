// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------


namespace Aurena.Core.Events;

public sealed record SubsonicServerSettingsChangedEvent(
    bool Enabled,
    int Port,
    string Username,
    string Password,
    string ApiKey) : AppEvent, IIntegrationEvent;