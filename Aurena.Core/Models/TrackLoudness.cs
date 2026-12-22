// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Core.Models;

// A single track's persisted loudness measurement. Cross-cutting: keyed by the owning source plus the
// track id — the same composite key TrackRating uses — so any plugin's tracks (retro subsongs included,
// each already its own TrackId) are measured without per-plugin schema changes. Mirrors the Loudness
// value record field-for-field; a row's presence is what marks a track "analysed".
public sealed class TrackLoudness
{
    public SourceId SourceId { get; set; }
    public TrackId TrackId { get; set; }
    public double TrackGainDb { get; set; }
    public double AlbumGainDb { get; set; }
    public double TrackPeak { get; set; }
    public double AlbumPeak { get; set; }
    public double IntegratedLufs { get; set; }
    public double ReferenceLufs { get; set; }

    // Analysed (the gain/peak columns are valid) or Failed (analysis was attempted and couldn't produce a
    // value — the columns are default). A row is never persisted Unanalysed; that is the absence of a row.
    public LoudnessState Status { get; set; }

    // How the stored value was obtained (see LoudnessOrigin) — drives the scan precedence so a tag read can't
    // clobber a deep analysis. Rows migrated from before this field carry None (unknown), the lowest authority.
    public LoudnessOrigin Origin { get; set; }
    public DateTime UpdatedUtc { get; set; }
}