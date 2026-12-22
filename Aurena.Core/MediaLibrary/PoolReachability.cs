// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.MediaLibrary;

/// <summary>
///     Whether a media pool's storage can be walked right now. This is the reachability-vs-validity
///     distinction NAS support turns on: a network pool can be <em>offline</em> (the laptop is off the LAN,
///     the NAS is asleep) without being <em>wrong</em>. The scanner treats the two very differently — an
///     offline pool is preserved and its scan deferred; only an invalid pool is an error.
/// </summary>
public enum PoolReachability
{
    /// <summary>The pool's storage is reachable and can be enumerated now.</summary>
    Online,

    /// <summary>
    ///     A network pool that isn't reachable at the moment. Its data is intact — it simply can't be walked
    ///     until it comes back — so it is preserved and its scan deferred, never treated as an error.
    /// </summary>
    Offline,

    /// <summary>
    ///     The pool points at a location that doesn't exist and isn't merely offline — a Local Folder pool
    ///     whose directory is gone. The one genuine error state.
    /// </summary>
    Invalid
}