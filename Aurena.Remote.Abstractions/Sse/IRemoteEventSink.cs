// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Remote.Sse;

/// <summary>
///     Receives a server-sent event as a pre-serialized JSON payload. Each producer
///     serializes with its own source-gen context, so the transport never reflects
///     over an <see cref="object" /> (keeping the path AOT-clean).
/// </summary>
public interface IRemoteEventSink
{
    Task SendAsync(string eventName, string json);
}