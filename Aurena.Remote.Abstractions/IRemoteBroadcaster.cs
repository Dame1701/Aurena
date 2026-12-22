// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Remote;

/// <summary>
///     Pushes a server-sent event to every connected remote client. Implemented by the remote server and
///     resolved by plugins (in their Kestrel services) so a plugin can broadcast its own live updates
///     without the server knowing the plugin. The payload is pre-serialized JSON (see
///     <see cref="Sse.IRemoteEventSink" /> for the per-client equivalent).
/// </summary>
public interface IRemoteBroadcaster
{
    Task BroadcastAsync(string eventName, string json);
}