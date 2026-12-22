// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Models;
using Albums.Plugin.MediaScan;
using Albums.Plugin.Metadata;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Albums.Plugin.Tests;

// TrackIdentifier is the per-file scan decision tree: try the existing sidecar, fall back to a tag search,
// then the fingerprint (AcoustID→MusicBrainz) pipeline, mapping the outcome to a FileScanStatus + reason.
// Metadata clients and the sidecar are substituted; tag reading uses real WAV files (WavFixture).
public sealed class TrackIdentifierTests : IDisposable
{
    private readonly IMetadataManagementService _metadata = Substitute.For<IMetadataManagementService>();
    private readonly AcoustIdSettings _settings = new()
    {
        ApiKey = "key",
        MinimumConfidence = 0.8
    };
    private readonly ISidecarService _sidecar = Substitute.For<ISidecarService>();
    private readonly string _tempDir;

    public TrackIdentifierTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"aurena-trackid-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);

        // Default: no existing sidecar (forces the tag/fingerprint paths unless a test overrides it).
        _sidecar.ReadAsync(Arg.Any<string>()).Returns((TrackSidecar?)null);
        _metadata.SearchReleasesByTagsAsync(Arg.Any<EmbeddedTags>(), Arg.Any<CancellationToken>())
            .Returns(Array.Empty<ReleaseCandidate>());
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, true);
        }
    }

    private TrackIdentifier CreateService()
        => new(_metadata, _sidecar, new TagLibTagReader(), _settings, NullLogger<TrackIdentifier>.Instance);

    // Per-file identification is exercised through the public IdentifyTracksAsync surface — for a
    // single path it runs the same pipeline and reports the one result via the callback.
    private async Task<FileScanResult> IdentifyAsync(string path, bool forceRescan)
    {
        FileScanResult? captured = null;
        await CreateService().IdentifyTracksAsync([path], null, forceRescan, r => captured = r);
        return captured!;
    }

    private static TrackSidecar Sidecar(string mbId, double confidence)
        => new()
        {
            MbRecordingId = mbId,
            Title = "Title",
            Confidence = confidence
        };

    private static ReleaseCandidate Candidate(string releaseId)
        => new(
            releaseId, "Release", "Artist", 1, 1, 10,
            "2000", "Official", "GB", "rg", default, [], "2000");

    private string WriteWav(string name, string? title = null, string? artist = null)
    {
        var path = Path.Combine(_tempDir, name);
        WavFixture.Write(path, title, artist: artist);
        return path;
    }

    private static MusicBrainzRecording Recording(string mbId, double confidence)
        => new(mbId, "Title", "Artist", "Album", 2000, 1, confidence, [
        ], [
        ]);

    // ── Existing-sidecar reuse ───────────────────────────────────────────────────

    [Fact]
    public async Task IdentifyFile_UsesExistingSidecar_WithoutFingerprinting()
    {
        // Arrange — a confident sidecar already exists for the file.
        var path = WriteWav("01.wav");
        _sidecar.ReadAsync(path).Returns(Sidecar("rec-cached", 0.95));

        // Act
        var result = await IdentifyAsync(path, false);

        // Assert
        Assert.Equal(FileScanStatus.Matched, result.Status);
        Assert.Equal("rec-cached", result.Recording!.MbRecordingId);
        await _metadata.DidNotReceive().IdentifyByFingerprintAsync(
            Arg.Any<string>(), Arg.Any<EmbeddedTags>(), Arg.Any<string>(), Arg.Any<double>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task IdentifyFile_DiscardsLowConfidenceSidecar_AndFallsThrough()
    {
        // Arrange — sidecar confidence below the 0.5 fallback threshold is discarded, so a fresh
        // fingerprint lookup runs and supplies the match.
        var path = WriteWav("01.wav");
        _sidecar.ReadAsync(path).Returns(Sidecar("rec-stale", 0.3));
        _metadata.IdentifyByFingerprintAsync(path, Arg.Any<EmbeddedTags>(), "key", Arg.Any<double>(), Arg.Any<CancellationToken>())
            .Returns(new IdentificationResult(Recording("rec-fresh", 0.9), IdentificationStatus.Matched));

        // Act
        var result = await IdentifyAsync(path, false);

        // Assert
        Assert.Equal("rec-fresh", result.Recording!.MbRecordingId);
    }

    [Fact]
    public async Task IdentifyFile_ForceRescan_IgnoresSidecar_AndFingerprints()
    {
        // Arrange — even with a good sidecar, a force-rescan goes straight to fingerprinting.
        var path = WriteWav("01.wav");
        _sidecar.ReadAsync(path).Returns(Sidecar("rec-cached", 0.95));
        _metadata.IdentifyByFingerprintAsync(path, Arg.Any<EmbeddedTags>(), "key", Arg.Any<double>(), Arg.Any<CancellationToken>())
            .Returns(new IdentificationResult(Recording("rec-rescan", 0.9), IdentificationStatus.Matched));

        // Act
        var result = await IdentifyAsync(path, true);

        // Assert
        Assert.Equal("rec-rescan", result.Recording!.MbRecordingId);
        await _sidecar.DidNotReceive().ReadAsync(Arg.Any<string>());
    }

    // ── Tag-based search ─────────────────────────────────────────────────────────

    [Fact]
    public async Task IdentifyFile_WithSufficientTags_TriesTagSearchBeforeFingerprint()
    {
        // Arrange — the file has title+artist tags, so the tag search runs first and finds a release.
        var path = WriteWav("01.wav", "Tagged Song", "Tagged Artist");
        _metadata.SearchReleasesByTagsAsync(Arg.Any<EmbeddedTags>(), Arg.Any<CancellationToken>())
            .Returns([Candidate("rel-1")]);

        // Act
        var result = await IdentifyAsync(path, false);

        // Assert
        Assert.Equal(IdentificationSource.TagSearch, result.Source);
        Assert.Equal("rel-1", Assert.Single(result.Recording!.ReleaseCandidates).MbReleaseId);
        await _metadata.DidNotReceive().IdentifyByFingerprintAsync(
            Arg.Any<string>(), Arg.Any<EmbeddedTags>(), Arg.Any<string>(), Arg.Any<double>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task IdentifyFile_TagSearchHit_IsAGuess_NotAMatch()
    {
        // Arrange — a title/artist search hit names no recording.
        var path = WriteWav("01.wav", "Tagged Song", "Tagged Artist");
        _metadata.SearchReleasesByTagsAsync(Arg.Any<EmbeddedTags>(), Arg.Any<CancellationToken>())
            .Returns([Candidate("rel-1")]);

        // Act
        var result = await IdentifyAsync(path, false);

        // Assert — reported for review, and its confidence (which lands in the sidecar) cannot read as a match later.
        Assert.Equal(FileScanStatus.LowConfidence, result.Status);
        Assert.Equal(string.Empty, result.Recording!.MbRecordingId);
        Assert.True(result.Recording.Confidence < _settings.MinimumConfidence);
    }

    [Fact]
    public async Task IdentifyFile_TagSearchFindsNothing_FallsThroughToFingerprint()
    {
        // Arrange
        var path = WriteWav("01.wav", "Tagged Song", "Tagged Artist");
        _metadata.IdentifyByFingerprintAsync(path, Arg.Any<EmbeddedTags>(), "key", Arg.Any<double>(),
                Arg.Any<CancellationToken>())
            .Returns(new IdentificationResult(Recording("rec-fp", 0.9), IdentificationStatus.Matched));

        // Act
        var result = await IdentifyAsync(path, false);

        // Assert
        Assert.Equal(IdentificationSource.Fingerprint, result.Source);
        Assert.Equal("rec-fp", result.Recording!.MbRecordingId);
    }

    [Fact]
    public async Task IdentifyTracks_StartsEachSessionWithAFreshMetadataCache()
    {
        // Act
        await CreateService().IdentifyTracksAsync([], null, true, null);

        // Assert
        _metadata.Received(1).ClearSessionCache();
    }

    // ── Fingerprint status mapping ───────────────────────────────────────────────

    [Fact]
    public async Task IdentifyFile_NoApiKey_ReturnsFailed()
    {
        // Arrange — no tags (untagged file) → straight to fingerprinting, but no API key is configured.
        _settings.ApiKey = "";
        var path = WriteWav("01.wav");

        // Act
        var result = await IdentifyAsync(path, false);

        // Assert
        Assert.Equal(FileScanStatus.Failed, result.Status);
        Assert.Contains("API key", result.FailureReason);
    }

    [Fact]
    public Task IdentifyFile_FpcalcUnavailable_MapsToFailed()
        => AssertFingerprintFailureMaps(IdentificationStatus.FpcalcUnavailable, FileScanStatus.Failed, "fpcalc");

    [Fact]
    public Task IdentifyFile_FingerprintFailed_MapsToFailed()
        => AssertFingerprintFailureMaps(IdentificationStatus.FingerprintFailed, FileScanStatus.Failed,
            "Fingerprinting failed");

    [Fact]
    public Task IdentifyFile_NoMatch_MapsToNoMatch()
        => AssertFingerprintFailureMaps(IdentificationStatus.NoMatch, FileScanStatus.NoMatch, "No match");

    // The status enums are internal; a private helper keeps them out of the public [Fact] signatures
    // (xUnit requires public test methods, which can't take less-accessible parameter types).
    private async Task AssertFingerprintFailureMaps(
        IdentificationStatus identStatus, FileScanStatus expectedStatus, string reasonFragment)
    {
        var path = WriteWav("01.wav");
        _metadata.IdentifyByFingerprintAsync(path, Arg.Any<EmbeddedTags>(), "key", Arg.Any<double>(), Arg.Any<CancellationToken>())
            .Returns(new IdentificationResult(null, identStatus));

        var result = await IdentifyAsync(path, false);

        Assert.Equal(expectedStatus, result.Status);
        Assert.Contains(reasonFragment, result.FailureReason);
    }

    // ── Confidence → status + event ──────────────────────────────────────────────

    [Fact]
    public async Task IdentifyFile_ConfidenceBelowMinimum_IsLowConfidence()
    {
        // Arrange — a match below MinimumConfidence (0.8) is surfaced as LowConfidence for review.
        var path = WriteWav("01.wav");
        _metadata.IdentifyByFingerprintAsync(path, Arg.Any<EmbeddedTags>(), "key", Arg.Any<double>(), Arg.Any<CancellationToken>())
            .Returns(new IdentificationResult(Recording("rec-1", 0.6), IdentificationStatus.Matched));

        // Act
        var result = await IdentifyAsync(path, false);

        // Assert
        Assert.Equal(FileScanStatus.LowConfidence, result.Status);
    }

    [Fact]
    public async Task IdentifyTracks_InvokesCallbackPerFile()
    {
        // Arrange
        var a = WriteWav("a.wav");
        var b = WriteWav("b.wav");
        _metadata.IdentifyByFingerprintAsync(Arg.Any<string>(), Arg.Any<EmbeddedTags>(), "key", Arg.Any<double>(),
                Arg.Any<CancellationToken>())
            .Returns(ci => new IdentificationResult(Recording("rec", 0.9), IdentificationStatus.Matched));
        var results = new List<FileScanResult>();

        // Act
        await CreateService().IdentifyTracksAsync([a, b], null, false, r =>
        {
            lock (results)
            {
                results.Add(r);
            }
        });

        // Assert
        Assert.Equal(2, results.Count);
    }
}
