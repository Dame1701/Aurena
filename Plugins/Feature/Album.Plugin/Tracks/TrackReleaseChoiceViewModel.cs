// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Data.Models;
using Aurena.UI;
using ReactiveUI;

namespace Album.Plugin.Tracks;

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

internal class TrackReleaseChoiceViewModel : ViewModelBase
{
    public TrackReleaseChoiceViewModel(
        string trackName,
        string absolutePath,
        IReadOnlyList<ReleaseCandidate> candidates,
        string? preferredMbReleaseId = null)
    {
        TrackName = trackName;
        AbsolutePath = absolutePath;
        Candidates = candidates.Select(c => new ReleaseCandidateItemViewModel(c)).ToList();
        SelectedCandidate = preferredMbReleaseId is not null
            ? Candidates.FirstOrDefault(c => c.Candidate?.MbReleaseId == preferredMbReleaseId)
              ?? Candidates.FirstOrDefault()
            : Candidates.FirstOrDefault();
    }

    public string TrackName { get; }
    public string AbsolutePath { get; }
    public IReadOnlyList<ReleaseCandidateItemViewModel> Candidates { get; }

    public ReleaseCandidateItemViewModel? SelectedCandidate
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }
}