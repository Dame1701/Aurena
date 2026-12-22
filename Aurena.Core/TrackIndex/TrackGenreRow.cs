// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Core.TrackIndex;

// One row per (track, genre) in the kernel facet read model — the multi-valued genre facet, so a Genre
// rule compiles to an EXISTS subquery rather than forcing a single-genre column. Rebuilt from a track's
// pushed facets on every upsert. A Core POCO mapped by the kernel DbContext.
public sealed class TrackGenreRow
{
    public SourceId SourceId { get; set; }
    public TrackId TrackId { get; set; }
    public string Genre { get; set; } = string.Empty;
}