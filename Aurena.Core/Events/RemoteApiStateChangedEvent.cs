// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MessagePack;

namespace Aurena.Core.Events;

[MessagePackObject(true)]
public sealed record RemoteApiStateChangedEvent(bool Running, int Port, string? ErrorMessage = null) : AppEvent;