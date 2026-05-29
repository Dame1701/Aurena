using Album.Plugin.Data.Models;
using Album.Plugin.Metadata;
using Album.Plugin.Tracks;

namespace Audora.Tests.Album;

public class AlbumReleaseMatcherTests
{
    private readonly AlbumReleaseMatcher _matcher = new();

    private static ReleaseCandidate Candidate(
        string releaseId,
        string releaseName = "Release",
        string artist = "Artist",
        int totalTracks = 10,
        string releaseDate = "1990",
        string releaseGroupId = "rg-1") =>
        new(
            releaseId,
            releaseName,
            artist,
            TrackNumber: 1,
            DiscNumber: 1,
            totalTracks,
            releaseDate,
            Status: "Official",
            Country: "GB",
            releaseGroupId,
            ReleaseGroupPrimaryType.Album,
            ReleaseGroupSecondaryTypes: [],
            ReleaseGroupFirstReleaseDate: releaseDate);

    private static MusicBrainzRecording Recording(
        params ReleaseCandidate[] candidates) =>
        new(
            MbRecordingId: Guid.NewGuid().ToString(),
            Title: "Title",
            Artist: "Artist",
            Album: "Album",
            Year: 1990,
            TrackNumber: 1,
            Confidence: 0.95,
            ReleaseCandidates: candidates,
            Genres: []);

    [Fact]
    public void FindCandidateReleases_KeepsOnlyReleasesAtOrAboveEightyPercentCoverage()
    {
        // 10 tracks; "wide" appears in 8 (80%, threshold), "narrow" in 7 (below threshold).
        var wide = Candidate("wide");
        var narrow = Candidate("narrow");

        var recordings = new List<MusicBrainzRecording>();
        for (var i = 0; i < 5; i++)
        {
            recordings.Add(Recording(wide, narrow));
        }

        for (var i = 0; i < 3; i++)
        {
            recordings.Add(Recording(wide));
        }

        for (var i = 0; i < 2; i++)
        {
            recordings.Add(Recording(narrow));
        }

        var result = _matcher.FindCandidateReleases(recordings, totalTracks: 10);

        Assert.Single(result);
        Assert.Equal("wide", result[0].MbReleaseId);
    }

    [Fact]
    public void FindCandidateReleases_OrdersByCoverageThenExactTrackCountMatch()
    {
        // Both cover all 4 tracks; "exact" has TotalTracks matching, "loose" does not.
        var exact = Candidate("exact", totalTracks: 4);
        var loose = Candidate("loose", releaseName: "Other", totalTracks: 20);

        var recordings = Enumerable.Range(0, 4)
            .Select(_ => Recording(loose, exact))
            .ToList();

        var result = _matcher.FindCandidateReleases(recordings, totalTracks: 4);

        Assert.Equal(2, result.Count);
        Assert.Equal("exact", result[0].MbReleaseId);
    }

    [Fact]
    public void FindCandidateReleases_DeduplicatesByNameArtistAndYear()
    {
        // Two distinct release IDs that present as the same release to the user.
        var first = Candidate("id-a", releaseName: "Greatest Hits", artist: "Band", releaseDate: "1999-05-01");
        var second = Candidate("id-b", releaseName: "Greatest Hits", artist: "Band", releaseDate: "1999-11-20");

        var recordings = Enumerable.Range(0, 4)
            .Select(_ => Recording(first, second))
            .ToList();

        var result = _matcher.FindCandidateReleases(recordings, totalTracks: 4);

        Assert.Single(result);
    }

    [Fact]
    public void FindCandidateReleases_CountsEachReleaseOncePerRecording()
    {
        // A recording listing the same release twice must only contribute one to coverage.
        var dup = Candidate("dup");
        var recordings = new List<MusicBrainzRecording> { Recording(dup, dup) };

        var result = _matcher.FindCandidateReleases(recordings, totalTracks: 1);

        Assert.Single(result);
    }

    [Fact]
    public void FindCandidateReleases_ReturnsEmptyWhenNothingMeetsThreshold()
    {
        var only = Candidate("only");
        var recordings = new List<MusicBrainzRecording> { Recording(only) };

        // 1 covering track out of 10 is far below the 80% threshold.
        var result = _matcher.FindCandidateReleases(recordings, totalTracks: 10);

        Assert.Empty(result);
    }

    [Fact]
    public void FindAssignedRelease_ReturnsCandidateMatchingWinnerReleaseId()
    {
        var winner = Candidate("win");
        var other = Candidate("other");
        var recording = Recording(other, winner);

        var assigned = _matcher.FindAssignedRelease(recording, winner);

        Assert.NotNull(assigned);
        Assert.Equal("win", assigned!.MbReleaseId);
    }

    [Fact]
    public void FindAssignedRelease_ReturnsNullWhenWinnerAbsent()
    {
        var winner = Candidate("win");
        var recording = Recording(Candidate("other"));

        Assert.Null(_matcher.FindAssignedRelease(recording, winner));
    }

    [Fact]
    public void ResolveYear_PrefersFetchedDateWhenUsable()
    {
        var winner = Candidate("win", releaseDate: "1995");

        var year = _matcher.ResolveYear("1980-01-01", winner, recordings: []);

        Assert.Equal("1980-01-01", year);
    }

    [Fact]
    public void ResolveYear_FallsBackToEarliestCandidateDateInWinnersGroup()
    {
        var winner = Candidate("win", releaseDate: "2000", releaseGroupId: "rg-x");
        var recordings = new List<MusicBrainzRecording>
        {
            Recording(Candidate("a", releaseDate: "1998", releaseGroupId: "rg-x")),
            Recording(Candidate("b", releaseDate: "1985", releaseGroupId: "rg-x")),
            Recording(Candidate("c", releaseDate: "1970", releaseGroupId: "rg-other"))
        };

        // Fetched date too short to use → fall back to earliest in winner's group (rg-x), ignoring rg-other.
        var year = _matcher.ResolveYear("", winner, recordings);

        Assert.Equal("1985", year);
    }

    [Fact]
    public void ResolveYear_FallsBackToWinnerReleaseDateWhenNoCandidateDates()
    {
        var winner = Candidate("win", releaseDate: "2010", releaseGroupId: "rg-x");
        var recordings = new List<MusicBrainzRecording>
        {
            Recording(Candidate("a", releaseDate: "??", releaseGroupId: "rg-x"))
        };

        var year = _matcher.ResolveYear("", winner, recordings);

        Assert.Equal("2010", year);
    }

    [Fact]
    public void ResolveGenres_PrefersRecordingGenres()
    {
        var recording = new MusicBrainzRecording(
            "id", "Title", "Artist", "Album", 1990, 1, 0.9,
            ReleaseCandidates: [],
            Genres: ["Rock", "Indie"]);

        var genres = _matcher.ResolveGenres(recording, releaseGroupGenres: ["Pop"]);

        Assert.Equal(["Rock", "Indie"], genres);
    }

    [Fact]
    public void ResolveGenres_FallsBackToReleaseGroupGenres()
    {
        var recording = Recording();

        var genres = _matcher.ResolveGenres(recording, releaseGroupGenres: ["Jazz"]);

        Assert.Equal(["Jazz"], genres);
    }

    [Fact]
    public void ResolveGenres_ReturnsEmptyWhenNoSource()
    {
        var recording = Recording();

        Assert.Empty(_matcher.ResolveGenres(recording, releaseGroupGenres: []));
    }
}
