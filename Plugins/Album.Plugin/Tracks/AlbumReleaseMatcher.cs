// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Data.Models;
using Album.Plugin.Metadata;

namespace Album.Plugin.Tracks;

internal interface IAlbumReleaseMatcher
{
    IReadOnlyList<ReleaseCandidate> FindCandidateReleases(
        IReadOnlyList<MusicBrainzRecording> recordings, int totalTracks);

    ReleaseCandidate? FindAssignedRelease(MusicBrainzRecording recording, ReleaseCandidate winner);

    string ResolveYear(
        string fetchedFirstReleaseDate, ReleaseCandidate winner,
        IReadOnlyList<MusicBrainzRecording> recordings);

    IReadOnlyList<string> ResolveGenres(MusicBrainzRecording recording, IReadOnlyList<string> releaseGroupGenres);
}

internal sealed class AlbumReleaseMatcher : IAlbumReleaseMatcher
{
    private const double CoverageThreshold = 0.8;

    public IReadOnlyList<ReleaseCandidate> FindCandidateReleases(
        IReadOnlyList<MusicBrainzRecording> recordings, int totalTracks)
    {
        var coverage = new Dictionary<string, (int TrackCount, ReleaseCandidate Candidate)>();
        foreach (var recording in recordings)
        {
            var seen = new HashSet<string>();
            foreach (var candidate in recording.ReleaseCandidates)
            {
                if (!seen.Add(candidate.MbReleaseId))
                {
                    continue;
                }

                coverage[candidate.MbReleaseId] = coverage.TryGetValue(candidate.MbReleaseId, out var existing)
                    ? (existing.TrackCount + 1, existing.Candidate)
                    : (1, candidate);
            }
        }

        var threshold = (int)Math.Ceiling(totalTracks * CoverageThreshold);
        return coverage.Values
            .Where(v => v.TrackCount >= threshold)
            .OrderByDescending(v => v.TrackCount)
            .ThenByDescending(v => v.Candidate.TotalTracks == totalTracks ? 1 : 0)
            .Select(v => v.Candidate)
            .DistinctBy(c =>
            {
                var year = c.ReleaseDate.Length >= 4 ? c.ReleaseDate[..4] : c.ReleaseDate;
                return (c.ReleaseName, c.ArtistName, year);
            })
            .ToList();
    }

    public ReleaseCandidate? FindAssignedRelease(MusicBrainzRecording recording, ReleaseCandidate winner)
    {
        return recording.ReleaseCandidates.FirstOrDefault(c => c.MbReleaseId == winner.MbReleaseId);
    }

    public string ResolveYear(
        string fetchedFirstReleaseDate, ReleaseCandidate winner,
        IReadOnlyList<MusicBrainzRecording> recordings)
    {
        if (fetchedFirstReleaseDate.Length >= 4)
        {
            return fetchedFirstReleaseDate;
        }

        return recordings
                   .SelectMany(r => r.ReleaseCandidates)
                   .Where(rc => string.IsNullOrEmpty(winner.MbReleaseGroupId)
                                || rc.MbReleaseGroupId == winner.MbReleaseGroupId)
                   .Select(rc => rc.ReleaseDate)
                   .Where(d => d.Length >= 4)
                   .OrderBy(d => d)
                   .FirstOrDefault()
               ?? winner.ReleaseDate;
    }

    public IReadOnlyList<string> ResolveGenres(
        MusicBrainzRecording recording, IReadOnlyList<string> releaseGroupGenres)
    {
        return recording.Genres.Count > 0
            ? recording.Genres
            : releaseGroupGenres.Count > 0
                ? releaseGroupGenres
                : [];
    }
}