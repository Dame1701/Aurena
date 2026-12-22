// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Abstractions;

// A track that can carry a 0-5 star rating. The persisted value lives in the shared
// ratings store keyed by (SourceId, Id); this property is a hydrated convenience that
// the rating service populates and writes back through, so it is never a DB column.
public interface IRatableTrack : ITrack
{
    int Rating { get; set; }
}