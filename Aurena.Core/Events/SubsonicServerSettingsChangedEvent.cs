// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MessagePack;

namespace Aurena.Core.Events;

[MessagePackObject(true)]
public sealed record SubsonicServerSettingsChangedEvent(
    bool Enabled,
    int Port,
    string Username,
    string Password,
    string ApiKey) : AppEvent;