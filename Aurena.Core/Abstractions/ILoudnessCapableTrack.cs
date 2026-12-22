// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;

namespace Aurena.Core.Abstractions;

// A track that can carry a measured loudness (ReplayGain 2.0 / EBU R128). The persisted value lives in
// the shared loudness store keyed by (SourceId, Id); this property is a hydrated convenience the loudness
// service populates, so it is never a DB column. Null means "unanalysed" — 0 dB gain is a valid result,
// so absence, not a sentinel value, is the empty state. Mirrors IRatableTrack.
public interface ILoudnessCapableTrack : ITrack
{
    Loudness? Loudness { get; set; }
}