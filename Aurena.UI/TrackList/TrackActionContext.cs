// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Aurena.Core.Models;

namespace Aurena.UI.TrackList;

/// <summary>
///     Everything a row context action needs to act on the clicked track: the <see cref="Track" /> itself, the
///     <see cref="Collection" /> it was shown in, and its <see cref="Index" /> within that collection's ordered
///     tracks. The collection is what lets an action reach beyond the one track — e.g. enqueue it carrying its
///     collection so the play queue can switch to it gaplessly, or resolve a path from the collection's source.
///     Carried, not reconstructed: the list already knows the authoritative position when it builds the row
///     (which need not equal <see cref="ITrack.Index" /> — a grouped/filtered list orders differently), so an
///     action never has to look the track up again — a lookup that would be ambiguous with duplicate track ids.
/// </summary>
public sealed record TrackActionContext(ITrack Track, TrackCollection Collection, int Index);