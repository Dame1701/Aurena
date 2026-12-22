// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Aurena.Core.TypedIds;

namespace Aurena.Core;

// The single gateway to track loudness. Values are cached in memory and keyed by (SourceId, TrackId) so
// any plugin can measure its tracks without owning a schema. Unlike ratings, absence is never a sentinel
// number: a track measured at exactly 0 dB gain is a valid result, so a null return means "unanalysed".
// Writers are never a user click — scan-time tag reads and the R128 workflow node — so a write arrives
// off the UI thread and is broadcast as a TrackLoudnessChangedEvent for views to refresh in place.
public interface ILoudnessService
{
    Loudness? GetLoudness(SourceId sourceId, TrackId trackId);

    // The stored analysis state: Unanalysed when there is no row, else Analysed or Failed. A background
    // analyser reads this to resume — it re-analyses only Unanalysed tracks, skipping the ones a prior
    // pass already measured or marked as un-analysable.
    LoudnessState GetState(SourceId sourceId, TrackId trackId);

    Task SetLoudnessAsync(SourceId sourceId, TrackId trackId, Loudness loudness);

    // Marks a track as un-analysable (a corrupt/undecodable file) so a resume skips it instead of retrying
    // it forever. Stores no value — GetLoudness stays null — but GetState becomes Failed.
    Task SetFailedAsync(SourceId sourceId, TrackId trackId);

    Task LoadAsync();
}