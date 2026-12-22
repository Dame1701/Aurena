// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;

namespace Aurena.UI.TrackList;

// A track row that also carries a loudness badge — album and retro-collection rows do, a playlist row
// does not. Split from ITrackRowViewModel so TrackDetailsViewModelBase can apply a measurement to the
// lists that show one and skip the lists that don't, without either list carrying the handler itself.
public interface ILoudnessTrackRowViewModel : ITrackRowViewModel
{
    // Null = unanalysed. 0 dB is a valid result, so absence, not a sentinel, is the empty state.
    Loudness? Loudness { get; set; }

    // Lit by a running analysis the moment this track is measured, ahead of its group's commit.
    bool LoudnessMeasured { get; set; }
}
