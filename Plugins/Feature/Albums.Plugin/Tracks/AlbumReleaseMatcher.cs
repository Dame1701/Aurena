// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;

namespace Albums.Plugin.Tracks;

internal interface IAlbumReleaseMatcher
{
    IReadOnlyList<ReleaseCandidate> FindCandidateReleases(
        IReadOnlyList<MusicBrainzRecording> recordings, int totalTracks);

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
        // How many of the scanned recordings each release appears under, counting a release once per recording.
        var coverage = recordings
            .SelectMany(r => r.ReleaseCandidates.DistinctBy(c => c.MbReleaseId))
            .GroupBy(c => c.MbReleaseId)
            .Select(g => (TrackCount: g.Count(), Candidate: g.First()));

        var threshold = (int)Math.Ceiling(totalTracks * CoverageThreshold);
        return coverage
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
        => recording.Genres.Count > 0 ? recording.Genres : releaseGroupGenres;
}