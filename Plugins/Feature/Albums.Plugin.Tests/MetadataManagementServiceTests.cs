// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Models;
using Albums.Plugin.Metadata;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Albums.Plugin.Tests;

// MetadataManagementService orchestrates fingerprint (fpcalc → AcoustID → MusicBrainz) and tag-based
// track identification. Every dependency is an interface, so these tests drive the branching purely
// through substitutes: the status codes, the release-date fallback chain, the per-id caching, and the
// token-overlap scoring that gates a confident match.
public sealed class MetadataManagementServiceTests
{
    private readonly IAcoustIdClient _acoustId = Substitute.For<IAcoustIdClient>();
    private readonly IFpcalcService _fpcalc = Substitute.For<IFpcalcService>();
    private readonly IMusicBrainzClient _musicBrainz = Substitute.For<IMusicBrainzClient>();

    private MetadataManagementService CreateService()
        => new(
            _fpcalc, _acoustId, _musicBrainz, NullLogger<MetadataManagementService>.Instance);

    private const double MinimumConfidence = 0.8;

    private static EmbeddedTags Tags(string title = "Song", string artist = "Artist")
        => EmbeddedTags.Empty with
        {
            Title = title, Artist = artist, Album = "Album", Year = 2000, TrackNumber = 1, DiscNumber = 1
        };

    private static MusicBrainzRecording Recording(string id, string title, string artist, double confidence, IReadOnlyList<ReleaseCandidate>? candidates = null)
        => new(id, title, artist, "Album", 2000, 1, confidence, candidates ??
        [
        ], [
        ]);

    // ── IdentifyByFingerprint: failure statuses ──────────────────────────────────

    [Fact]
    public async Task IdentifyByFingerprint_FpcalcUnavailable_ReturnsFpcalcUnavailableStatus()
    {
        // Arrange — no fingerprint and fpcalc reports unavailable.
        _fpcalc.GetFingerprintAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new FpcalcNotInstalledException("fpcalc", new InvalidOperationException()));

        // Act
        var result = await CreateService().IdentifyByFingerprintAsync("/x.flac", Tags(), "key", MinimumConfidence);

        // Assert
        Assert.Equal(IdentificationStatus.FpcalcUnavailable, result.Status);
        Assert.Null(result.Recording);
    }

    [Fact]
    public async Task IdentifyByFingerprint_FingerprintFails_ButFpcalcAvailable_ReturnsFingerprintFailed()
    {
        // Arrange — fpcalc is present but produced no fingerprint (e.g. a decode failure).
        _fpcalc.GetFingerprintAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns((FpcalcResult?)null);

        // Act
        var result = await CreateService().IdentifyByFingerprintAsync("/x.flac", Tags(), "key", MinimumConfidence);

        // Assert
        Assert.Equal(IdentificationStatus.FingerprintFailed, result.Status);
    }

    [Fact]
    public async Task IdentifyByFingerprint_NoAcoustIdCandidates_ReturnsNoMatch()
    {
        // Arrange
        _fpcalc.GetFingerprintAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new FpcalcResult("fp", 180));
        _acoustId.LookupAsync("key", "fp", 180, Arg.Any<CancellationToken>())
            .Returns(Array.Empty<AcoustIdMatch>());

        // Act
        var result = await CreateService().IdentifyByFingerprintAsync("/x.flac", Tags(), "key", MinimumConfidence);

        // Assert
        Assert.Equal(IdentificationStatus.NoMatch, result.Status);
    }

    [Fact]
    public async Task IdentifyByFingerprint_AllCandidatesBelowMinScore_ReturnsNoMatch()
    {
        // Arrange — the only candidate scores below the 0.4 floor, so it is never looked up.
        _fpcalc.GetFingerprintAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new FpcalcResult("fp", 180));
        _acoustId.LookupAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<double>(), Arg.Any<CancellationToken>())
            .Returns(new[]
            {
                new AcoustIdMatch("rec-low", 0.2)
            });

        // Act
        var result = await CreateService().IdentifyByFingerprintAsync("/x.flac", Tags(), "key", MinimumConfidence);

        // Assert
        Assert.Equal(IdentificationStatus.NoMatch, result.Status);
        await _musicBrainz.DidNotReceive()
            .GetRecordingAsync(Arg.Any<string>(), Arg.Any<double>(), Arg.Any<CancellationToken>());
    }

    // ── IdentifyByFingerprint: success ───────────────────────────────────────────

    [Fact]
    public async Task IdentifyByFingerprint_MatchingRecording_ReturnsMatched()
    {
        // Arrange — a strong candidate whose title/artist align with the tags.
        _fpcalc.GetFingerprintAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new FpcalcResult("fp", 200));
        _acoustId.LookupAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<double>(), Arg.Any<CancellationToken>())
            .Returns(new[]
            {
                new AcoustIdMatch("rec-1", 0.95)
            });
        _musicBrainz.GetRecordingAsync("rec-1", 0.95, Arg.Any<CancellationToken>())
            .Returns(Recording("rec-1", "Song", "Artist", 0.95));
        // No extra recordings from the supplement search.
        _musicBrainz.SearchRecordingsAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Array.Empty<ReleaseCandidate>());

        // Act
        var result = await CreateService().IdentifyByFingerprintAsync("/x.flac", Tags(), "key", MinimumConfidence);

        // Assert
        Assert.Equal(IdentificationStatus.Matched, result.Status);
        Assert.Equal("rec-1", result.Recording!.MbRecordingId);
    }

    [Fact]
    public async Task IdentifyByFingerprint_StopsAfterMaxThreeCandidates()
    {
        // Arrange — five qualifying candidates with low title overlap so the confidence threshold is
        // never hit; the service must still cap MusicBrainz lookups at MaxCandidates (3).
        _fpcalc.GetFingerprintAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new FpcalcResult("fp", 200));
        var matches = Enumerable.Range(0, 5)
            .Select(i => new AcoustIdMatch($"rec-{i}", 0.9))
            .ToArray();
        _acoustId.LookupAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<double>(), Arg.Any<CancellationToken>())
            .Returns(matches);
        _musicBrainz.GetRecordingAsync(Arg.Any<string>(), Arg.Any<double>(), Arg.Any<CancellationToken>())
            .Returns(ci => Recording((string)ci[0], "Totally Different Title", "Other", (double)ci[1]));
        _musicBrainz.SearchRecordingsAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Array.Empty<ReleaseCandidate>());

        // Act
        var result = await CreateService().IdentifyByFingerprintAsync("/x.flac", Tags(), "key", MinimumConfidence);

        // Assert — matched (best of the three), but no more than three recordings were fetched.
        Assert.Equal(IdentificationStatus.Matched, result.Status);
        await _musicBrainz.Received(3)
            .GetRecordingAsync(Arg.Any<string>(), Arg.Any<double>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task IdentifyByFingerprint_MusicBrainzUnavailable_IsNotRememberedAsNoMatch()
    {
        // Arrange — the first lookup of the recording fails in transit; the second finds it.
        _fpcalc.GetFingerprintAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new FpcalcResult("fp", 200));
        _acoustId.LookupAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<double>(), Arg.Any<CancellationToken>())
            .Returns(new[]
            {
                new AcoustIdMatch("rec-1", 0.95)
            });
        _musicBrainz.GetRecordingAsync("rec-1", 0.95, Arg.Any<CancellationToken>())
            .Returns(
                Task.FromException<MusicBrainzRecording?>(
                    new MusicBrainzUnavailableException("offline", new HttpRequestException())),
                Task.FromResult<MusicBrainzRecording?>(Recording("rec-1", "Song", "Artist", 0.95)));
        _musicBrainz.SearchRecordingsAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Array.Empty<ReleaseCandidate>());
        var service = CreateService();

        // Act
        var whileOffline = await service.IdentifyByFingerprintAsync("/x.flac", Tags(), "key", MinimumConfidence);
        var backOnline = await service.IdentifyByFingerprintAsync("/x.flac", Tags(), "key", MinimumConfidence);

        // Assert
        Assert.Equal(IdentificationStatus.NoMatch, whileOffline.Status);
        Assert.Equal(IdentificationStatus.Matched, backOnline.Status);
    }

    // ── SearchReleasesByTags ───────────────────────────────────────────────────────────

    [Fact]
    public async Task SearchReleasesByTags_NoReleases_ReturnsNone()
    {
        // Arrange
        _musicBrainz.SearchRecordingsAsync("Song", "Artist", Arg.Any<CancellationToken>())
            .Returns(Array.Empty<ReleaseCandidate>());

        // Act / Assert
        Assert.Empty(await CreateService().SearchReleasesByTagsAsync(Tags()));
    }

    [Fact]
    public async Task SearchReleasesByTags_SearchesOnTheTagsTitleAndArtist()
    {
        // Arrange
        var candidates = new[]
        {
            Candidate("rel-1")
        };
        _musicBrainz.SearchRecordingsAsync("My Song", "My Artist", Arg.Any<CancellationToken>())
            .Returns(candidates);

        // Act
        var releases = await CreateService().SearchReleasesByTagsAsync(Tags("My Song", "My Artist"));

        // Assert
        Assert.Equal("rel-1", Assert.Single(releases).MbReleaseId);
    }

    // ── GetFirstReleaseDate fallback chain ───────────────────────────────────────

    [Fact]
    public async Task GetFirstReleaseDate_PrefersReleaseGroupInfo()
    {
        // Arrange
        _musicBrainz.GetReleaseGroupAsync("rg-1", Arg.Any<CancellationToken>())
            .Returns(new ReleaseGroupInfo("rg-1", "1975-11-21", []));

        // Act
        var date = await CreateService().GetFirstReleaseDateAsync("rg-1", "rel-1");

        // Assert — the release id is never consulted when the group already has a date.
        Assert.Equal("1975-11-21", date);
        await _musicBrainz.DidNotReceive()
            .GetReleaseGroupViaReleaseAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetFirstReleaseDate_NoGroupAndNoReleaseId_ReturnsEmpty()
        // Arrange / Act / Assert
        => Assert.Equal(string.Empty, await CreateService().GetFirstReleaseDateAsync("", ""));

    [Fact]
    public async Task GetFirstReleaseDate_FallsBackToReleaseLookup()
    {
        // Arrange — no group id, so resolve via the release, which yields a stub carrying the date.
        _musicBrainz.GetReleaseGroupViaReleaseAsync("rel-9", Arg.Any<CancellationToken>())
            .Returns(new ReleaseGroupInfo("rg-9", "1980-01-01", []));

        // Act
        var date = await CreateService().GetFirstReleaseDateAsync("", "rel-9");

        // Assert
        Assert.Equal("1980-01-01", date);
    }

    // ── Caching ──────────────────────────────────────────────────────────────────

    [Fact]
    public async Task GetFirstReleaseDate_CachesReleaseGroupInfo_AcrossCalls()
    {
        // Arrange
        _musicBrainz.GetReleaseGroupAsync("rg-1", Arg.Any<CancellationToken>())
            .Returns(new ReleaseGroupInfo("rg-1", "1975-11-21", ["Rock"]));
        var service = CreateService();

        // Act — two date lookups plus a genre read, all for the same group.
        await service.GetFirstReleaseDateAsync("rg-1", "rel-1");
        await service.GetFirstReleaseDateAsync("rg-1", "rel-1");
        var genres = service.GetCachedReleaseGroupGenres("rg-1");

        // Assert — the group was fetched once and its genres are now served from cache.
        await _musicBrainz.Received(1).GetReleaseGroupAsync("rg-1", Arg.Any<CancellationToken>());
        Assert.Equal(["Rock"], genres);
    }

    [Fact]
    public void GetCachedReleaseGroupGenres_UnknownId_ReturnsEmpty()
    {
        Assert.Empty(CreateService().GetCachedReleaseGroupGenres("never-seen"));
    }

    [Fact]
    public async Task ClearSessionCache_DropsCachedGenres()
    {
        // Arrange
        _musicBrainz.GetReleaseGroupAsync("rg-1", Arg.Any<CancellationToken>())
            .Returns(new ReleaseGroupInfo("rg-1", "1975-11-21", ["Rock"]));
        var service = CreateService();
        await service.GetFirstReleaseDateAsync("rg-1", "rel-1");

        // Act
        service.ClearSessionCache();

        // Assert
        Assert.Empty(service.GetCachedReleaseGroupGenres("rg-1"));
    }

    // ── Helpers ──────────────────────────────────────────────────────────────────

    private static ReleaseCandidate Candidate(string releaseId)
        => new(
            releaseId, "Release", "Artist", 1, 1, 10,
            "2000", "Official", "GB", "rg", default, [], "2000");
}