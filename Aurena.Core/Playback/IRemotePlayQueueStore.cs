// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;

namespace Aurena.Core.Playback;

/// <summary>
///     Durable storage for a remote client's saved play queue (the Subsonic <c>savePlayQueue</c>/
///     <c>getPlayQueue</c> state), keyed by user. Host-level remote-serving state, distinct from the local
///     "Up Next" queue — the remote layer saves and restores the client's own queue through this contract,
///     without depending on the data layer directly.
/// </summary>
public interface IRemotePlayQueueStore
{
    /// <summary>The user's saved queue, or <c>null</c> when they have never saved one.</summary>
    Task<RemotePlayQueue?> LoadAsync(string username);

    /// <summary>Saves (inserts or replaces) the user's queue.</summary>
    Task SaveAsync(RemotePlayQueue queue);
}