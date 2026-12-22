// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Extensibility;

/// <summary>
///     How a library slice reports how much pool-scoped content it holds, so the host can tell the user what a
///     media-pool delete will remove before they confirm it. The host sums every contributor's count into the
///     delete confirmation without ever naming a plugin's domain type — an album/retro slice answers for its
///     own tracks.
///     <para>
///         Read-only by design: the actual hard-cascade prune runs off <c>MediaPoolRemovedEvent</c> on each
///         slice's own bus lane (so the DB write stays where the slice owns it), not through this contract.
///     </para>
/// </summary>
public interface IPoolContentContributor
{
    /// <summary>
    ///     How many library tracks this contributor holds in the given pool. Zero when the pool holds none of
    ///     this slice's content (or the slice is empty), which is a perfectly ordinary answer.
    /// </summary>
    Task<int> CountTracksInPoolAsync(MediaPoolId poolId);
}