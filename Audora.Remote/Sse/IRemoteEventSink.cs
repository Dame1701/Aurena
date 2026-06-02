// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Audora.Remote.Sse;

/// <summary>
///     Receives a server-sent event as a pre-serialized JSON payload. Each producer
///     serializes with its own source-gen context, so the transport never reflects
///     over an <see cref="object" /> (keeping the path AOT-clean).
/// </summary>
public interface IRemoteEventSink
{
    Task SendAsync(string eventName, string json);
}
