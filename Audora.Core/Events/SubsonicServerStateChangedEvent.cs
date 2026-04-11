// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MessagePack;

namespace Audora.Core.Events;

public enum SubsonicServerState
{
    Stopped,
    Starting,
    Running,
    Failed
}

[MessagePackObject(true)]
public sealed record SubsonicServerStateChangedEvent(
    SubsonicServerState State,
    string? ErrorMessage = null) : AppEvent;
