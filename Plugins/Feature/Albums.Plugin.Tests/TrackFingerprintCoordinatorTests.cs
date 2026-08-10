// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Models;
using Albums.Plugin.MediaScan;
using Albums.Plugin.Metadata;
using Albums.Plugin.Tracks;
using NSubstitute;

namespace Albums.Plugin.Tests;

public class TrackFingerprintCoordinatorTests
{
    private static readonly AcoustIdSettings Settings = new()
    {
        MinimumConfidence = 0.8
    };

    [Fact]
    public void BuildTooltip_NoMatch_UsesFallbackText()
    {
        AssertTooltipFallback(FileScanStatus.NoMatch, "No match found in MusicBrainz");
    }

    [Fact]
    public void BuildTooltip_Failed_UsesFallbackText()
    {
        AssertTooltipFallback(FileScanStatus.Failed, "Fingerprinting failed");
    }

    // FileScanStatus is internal; a private helper keeps it out of the public [Fact] signatures.
    private void AssertTooltipFallback(FileScanStatus status, string expected)
    {
        var coordinator = Build(Substitute.For<ITrackIdentificationService>());
        var result = new FileScanResult("f.flac", "t", "a", null, status);

        var tooltip = coordinator.BuildTooltip(result);

        Assert.Equal(expected, tooltip);
    }

    [Fact]
    public void BuildTooltip_Matched_ReportsConfidence()
    {
        // Arrange
        var coordinator = Build(Substitute.For<ITrackIdentificationService>());
        var result = new FileScanResult("f.flac", "t", "a", Recording("r1", "Song", 1, 0.97),
            FileScanStatus.Matched);

        // Act
        var tooltip = coordinator.BuildTooltip(result);

        // Assert
        Assert.Contains("97", tooltip);
    }

    [Fact]
    public async Task ResolveOutcomeAsync_NoWinner_LeavesAlbumMetadataAndShapesTrackSidecar()
    {
        // Arrange — recording carries its own genres and the edit index is non-numeric
        var identification = Substitute.For<ITrackIdentificationService>();
        var coordinator = Build(identification);
        var rec = Recording("r1", "Comfortably Numb", 6, genres: ["Jazz"]);
        var inputs = new List<FingerprintTrackInput>
        {
            new("k1", rec, "", 2)
        };

        // Act
        var outcome = await coordinator.ResolveOutcomeAsync(null, inputs, CancellationToken.None);

        // Assert — no release chosen, so album fields stay null
        Assert.Null(outcome.CollectionName);
        Assert.Null(outcome.CollectionArtist);
        Assert.Null(outcome.CollectionYear);
        Assert.Null(outcome.AlbumSidecar);
        await identification.DidNotReceive()
            .GetFirstReleaseDateAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());

        var track = Assert.Single(outcome.Tracks);
        Assert.Null(track.ChosenRelease);
        Assert.Equal("Comfortably Numb", track.Name);
        Assert.Equal("Comfortably Numb", track.ProposedSidecar.Title);
        Assert.Equal("r1", track.ProposedSidecar.MbRecordingId);
        Assert.Equal(6u, track.ProposedSidecar.TrackNumber); // unparsable EditIndex falls back to recording
        Assert.Equal(2u, track.ProposedSidecar.DiscNumber);
        Assert.Equal(["Jazz"], track.ProposedSidecar.Genres);
    }

    [Fact]
    public async Task ResolveOutcomeAsync_WithWinner_ResolvesAlbumMetadataAndAssignsRelease()
    {
        // Arrange
        var identification = Substitute.For<ITrackIdentificationService>();
        identification.GetFirstReleaseDateAsync("rg1", "rel1", Arg.Any<CancellationToken>())
            .Returns("1985-03-01");
        identification.GetCachedReleaseGroupGenres("rg1").Returns(["Rock"]);
        var coordinator = Build(identification);

        var winner = Candidate("rel1");
        var rec = Recording("r1", "Hey You", 1, candidates: [Candidate("rel1")]);
        var inputs = new List<FingerprintTrackInput>
        {
            new("k1", rec, "5", 1)
        };

        // Act
        var outcome = await coordinator.ResolveOutcomeAsync(winner, inputs, CancellationToken.None);

        // Assert — album metadata resolved from the winner + identification service
        Assert.Equal("The Wall", outcome.CollectionName);
        Assert.Equal("Pink Floyd", outcome.CollectionArtist);
        Assert.Equal("1985", outcome.CollectionYear);
        Assert.NotNull(outcome.AlbumSidecar);
        Assert.Equal("1985-03-01", outcome.AlbumSidecar!.OriginalReleaseDate);
        Assert.Equal(["Rock"], outcome.AlbumSidecar.Genres);

        var track = Assert.Single(outcome.Tracks);
        Assert.NotNull(track.ChosenRelease);
        Assert.Equal("rel1", track.ChosenRelease!.MbReleaseId);
        Assert.Equal(5u, track.ProposedSidecar.TrackNumber); // from EditIndex
        Assert.Equal(["Rock"], track.ProposedSidecar.Genres); // recording had none, falls back to release group
    }

    [Fact]
    public void DescribePersistedMatch_AboveThreshold_MatchedWithScanDate()
    {
        var coordinator = Build(Substitute.For<ITrackIdentificationService>());
        var sidecar = new TrackSidecar
        {
            MbRecordingId = "r1",
            Confidence = 0.97,
            FingerprintedAt = new DateTimeOffset(2026, 6, 14, 9, 0, 0, TimeSpan.Zero)
        };

        var (status, tooltip) = coordinator.DescribePersistedMatch(sidecar);

        Assert.Equal(TrackFingerprintStatus.Matched, status);
        Assert.Contains("97", tooltip);
        Assert.Contains($"Last scan: {sidecar.FingerprintedAt.ToLocalTime():yyyy-MM-dd}", tooltip);
    }

    [Fact]
    public void DescribePersistedMatch_BelowThreshold_LowConfidence()
    {
        var coordinator = Build(Substitute.For<ITrackIdentificationService>());
        var sidecar = new TrackSidecar
        {
            MbRecordingId = "r1",
            Confidence = 0.5,
            FingerprintedAt = DateTimeOffset.UtcNow
        };

        var (status, tooltip) = coordinator.DescribePersistedMatch(sidecar);

        Assert.Equal(TrackFingerprintStatus.LowConfidence, status);
        Assert.Contains("threshold", tooltip);
    }

    [Fact]
    public void DescribePersistedMatch_NoRecordingId_None()
    {
        var coordinator = Build(Substitute.For<ITrackIdentificationService>());
        var sidecar = new TrackSidecar
        {
            Confidence = 0.97,
            FingerprintedAt = DateTimeOffset.UtcNow
        };

        var (status, tooltip) = coordinator.DescribePersistedMatch(sidecar);

        Assert.Equal(TrackFingerprintStatus.None, status);
        Assert.Empty(tooltip);
    }

    [Fact]
    public void DescribePersistedMatch_LegacySidecarWithoutConfidence_None()
    {
        var coordinator = Build(Substitute.For<ITrackIdentificationService>());
        var sidecar = new TrackSidecar
        {
            MbRecordingId = "r1"
        }; // Confidence 0, FingerprintedAt default

        var (status, _) = coordinator.DescribePersistedMatch(sidecar);

        Assert.Equal(TrackFingerprintStatus.None, status);
    }

    [Fact]
    public void DescribePersistedMatch_VerdictFollowsThreshold()
    {
        // The same stored confidence flips verdict when the minimum-confidence setting changes.
        var sidecar = new TrackSidecar
        {
            MbRecordingId = "r1",
            Confidence = 0.7,
            FingerprintedAt = DateTimeOffset.UtcNow
        };
        var matcher = new AlbumReleaseMatcher();
        var identification = Substitute.For<ITrackIdentificationService>();

        var strict = new TrackFingerprintCoordinator(
            identification, matcher, new AcoustIdSettings
            {
                MinimumConfidence = 0.8
            });
        var lenient = new TrackFingerprintCoordinator(
            identification, matcher, new AcoustIdSettings
            {
                MinimumConfidence = 0.6
            });

        Assert.Equal(TrackFingerprintStatus.LowConfidence, strict.DescribePersistedMatch(sidecar).Status);
        Assert.Equal(TrackFingerprintStatus.Matched, lenient.DescribePersistedMatch(sidecar).Status);
    }

    private static TrackFingerprintCoordinator Build(ITrackIdentificationService identification)
        => new(identification, new AlbumReleaseMatcher(), Settings);

    private static MusicBrainzRecording Recording(
        string id, string title, int trackNumber, double confidence = 0.95,
        IReadOnlyList<ReleaseCandidate>? candidates = null, IReadOnlyList<string>? genres = null)
        => new(id, title, "Artist", "Album", 1985, trackNumber, confidence,
            candidates ?? [], genres ?? []);

    private static ReleaseCandidate Candidate(string releaseId, string groupId = "rg1")
        => new(releaseId, "The Wall", "Pink Floyd", 1, 1, 26, "1979-11-30",
            "Official", "GB", groupId, ReleaseGroupPrimaryType.Album, [], "1979");
}