// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;

namespace Albums.Plugin.Tracks;

// One row in the album picker: a MusicBrainz release, or the "keep current" entry (no candidate).
internal class ReleaseCandidateItemViewModel
{
    public ReleaseCandidateItemViewModel(ReleaseCandidate candidate)
    {
        Candidate = candidate;
        var year = candidate.ReleaseDate.Length >= 4 ? candidate.ReleaseDate[..4] : candidate.ReleaseDate;
        DisplayText = $"{candidate.ReleaseName} ({year}) — {candidate.ArtistName}";
    }

    internal ReleaseCandidateItemViewModel(string displayText)
    {
        Candidate = null;
        DisplayText = displayText;
    }

    public ReleaseCandidate? Candidate { get; }
    public string DisplayText { get; }
}
