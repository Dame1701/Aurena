// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Scrobbling.Plugin.Scrobbling;

/// <summary>
///     The durable buffer between "a listen became eligible" and "it was accepted by the service".
///     The eligibility tracker only ever <see cref="EnqueueAsync" />s; a separate flush loop drains the
///     store over HTTP. Enqueuing is decoupled from sending so a listen is safe the moment it counts,
///     independent of network state or app lifetime.
/// </summary>
internal interface IScrobbleQueue
{
    Task EnqueueAsync(Listen listen, CancellationToken ct);
}