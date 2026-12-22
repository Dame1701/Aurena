// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;

namespace Aurena.Core.Abstractions;

/// <summary>
///     The public, cross-assembly seam for freezing a single live <see cref="ITrack" /> into a
///     deeply-immutable by-value copy, returned through the read-only <see cref="ITrack" /> surface.
///     Use it when a bus payload must stay typed on <see cref="ITrack" /> — e.g. a search-result row
///     whose track doubles as an in-process drag payload (<c>DataFormat&lt;ITrack&gt;</c>), so it needs to
///     be an <see cref="ITrack" /> instance yet must never be the live, mutable entity. The concrete
///     snapshot type stays internal to Core; callers only ever see <see cref="ITrack" />. Idempotent — an
///     already-frozen track is returned as-is.
/// </summary>
public static class TrackFreezeExtensions
{
    public static ITrack Freeze(this ITrack source) => TrackSnapshot.From(source);
}