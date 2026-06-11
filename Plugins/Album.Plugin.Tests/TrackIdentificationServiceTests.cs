using Album.Plugin.Events;
using Album.Plugin.MediaScan;
using Album.Plugin.Metadata;
using Audora.Testing;
using Audora.UI;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using AlbumContext = Album.Plugin.Data.Repository.AlbumContext;
using AlbumRepository = Album.Plugin.Data.Repository.AlbumRepository;
using IAlbumRepository = Album.Plugin.Data.Repository.IAlbumRepository;
using AlbumEntity = Album.Plugin.Data.Models.Album;

namespace Album.Plugin.Tests;

// TrackIdentificationService is the per-file scan decision tree: try the existing sidecar, fall back to
// a tag search, then the fingerprint (AcoustID→MusicBrainz) pipeline, mapping the outcome to a
// FileScanStatus + reason. Metadata clients and the sidecar are substituted; tag reading uses real
// WAV files (WavFixture). UpdateAlbumDetailsAsync runs against an in-memory AlbumContext.
public sealed class TrackIdentificationServiceTests : IDisposable
{
    private readonly IMetadataManagementService _metadata = Substitute.For<IMetadataManagementService>();
    private readonly ISidecarService _sidecar = Substitute.For<ISidecarService>();
    private readonly SyncBus _bus = new();
    private readonly AcoustIdSettings _settings = new() { ApiKey = "key", MinimumConfidence = 0.8 };
    private readonly SqliteConnection _connection;
    private readonly ServiceProvider _provider;
    private readonly string _tempDir;

    public TrackIdentificationServiceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();
        var services = new ServiceCollection();
        services.AddDbContext<AlbumContext>(o => o.UseSqlite(_connection));
        services.AddScoped<IAlbumRepository, AlbumRepository>();
        _provider = services.BuildServiceProvider();
        using var scope = _provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<AlbumContext>().Database.EnsureCreated();

        _tempDir = Path.Combine(Path.GetTempPath(), $"audora-trackid-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);

        // Default: no existing sidecar (forces the tag/fingerprint paths unless a test overrides it).
        _sidecar.ReadAsRecordingAsync(Arg.Any<string>()).Returns((MusicBrainzRecording?)null);
    }

    public void Dispose()
    {
        _provider.Dispose();
        _connection.Dispose();
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    private TrackIdentificationService CreateService()
    {
        return new TrackIdentificationService(
            _metadata, _sidecar, _provider.GetRequiredService<IServiceScopeFactory>(),
            _bus, _settings, NullLogger<TrackIdentificationService>.Instance);
    }

    private string WriteWav(string name, string? title = null, string? artist = null)
    {
        var path = Path.Combine(_tempDir, name);
        WavFixture.Write(path, title: title, artist: artist);
        return path;
    }

    private static MusicBrainzRecording Recording(string mbId, double confidence)
    {
        return new MusicBrainzRecording(mbId, "Title", "Artist", "Album", 2000, 1, confidence, [], []);
    }

    // ── Existing-sidecar reuse ───────────────────────────────────────────────────

    [Fact]
    public async Task IdentifyFile_UsesExistingSidecar_WithoutFingerprinting()
    {
        // Arrange — a confident sidecar already exists for the file.
        var path = WriteWav("01.wav");
        _sidecar.ReadAsRecordingAsync(path).Returns(Recording("rec-cached", 0.95));

        // Act
        var result = await CreateService().IdentifyFileAsync(path, null, forceRescan: false);

        // Assert
        Assert.Equal(FileScanStatus.Matched, result.Status);
        Assert.Equal("rec-cached", result.Recording!.MbRecordingId);
        await _metadata.DidNotReceive().IdentifyByFingerprintAsync(
            Arg.Any<string>(), Arg.Any<TrackTags>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task IdentifyFile_DiscardsLowConfidenceSidecar_AndFallsThrough()
    {
        // Arrange — sidecar confidence below the 0.5 fallback threshold is discarded, so a fresh
        // fingerprint lookup runs and supplies the match.
        var path = WriteWav("01.wav");
        _sidecar.ReadAsRecordingAsync(path).Returns(Recording("rec-stale", 0.3));
        _metadata.IdentifyByFingerprintAsync(path, Arg.Any<TrackTags>(), "key", Arg.Any<CancellationToken>())
            .Returns(new IdentificationResult(Recording("rec-fresh", 0.9), IdentificationStatus.Matched));

        // Act
        var result = await CreateService().IdentifyFileAsync(path, null, forceRescan: false);

        // Assert
        Assert.Equal("rec-fresh", result.Recording!.MbRecordingId);
    }

    [Fact]
    public async Task IdentifyFile_ForceRescan_IgnoresSidecar_AndFingerprints()
    {
        // Arrange — even with a good sidecar, a force-rescan goes straight to fingerprinting.
        var path = WriteWav("01.wav");
        _sidecar.ReadAsRecordingAsync(path).Returns(Recording("rec-cached", 0.95));
        _metadata.IdentifyByFingerprintAsync(path, Arg.Any<TrackTags>(), "key", Arg.Any<CancellationToken>())
            .Returns(new IdentificationResult(Recording("rec-rescan", 0.9), IdentificationStatus.Matched));

        // Act
        var result = await CreateService().IdentifyFileAsync(path, null, forceRescan: true);

        // Assert
        Assert.Equal("rec-rescan", result.Recording!.MbRecordingId);
        await _sidecar.DidNotReceive().ReadAsRecordingAsync(Arg.Any<string>());
    }

    // ── Tag-based search ─────────────────────────────────────────────────────────

    [Fact]
    public async Task IdentifyFile_WithSufficientTags_TriesTagSearchBeforeFingerprint()
    {
        // Arrange — the file has title+artist tags, so the tag search runs first and matches.
        var path = WriteWav("01.wav", title: "Tagged Song", artist: "Tagged Artist");
        _metadata.IdentifyByTagsAsync(Arg.Any<TrackTags>(), Arg.Any<CancellationToken>())
            .Returns(Recording("rec-bytags", 0.9));

        // Act
        var result = await CreateService().IdentifyFileAsync(path, null, forceRescan: false);

        // Assert
        Assert.Equal("rec-bytags", result.Recording!.MbRecordingId);
        await _metadata.DidNotReceive().IdentifyByFingerprintAsync(
            Arg.Any<string>(), Arg.Any<TrackTags>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    // ── Fingerprint status mapping ───────────────────────────────────────────────

    [Fact]
    public async Task IdentifyFile_NoApiKey_ReturnsFailed()
    {
        // Arrange — no tags (untagged file) → straight to fingerprinting, but no API key is configured.
        _settings.ApiKey = "";
        var path = WriteWav("01.wav");

        // Act
        var result = await CreateService().IdentifyFileAsync(path, null, forceRescan: false);

        // Assert
        Assert.Equal(FileScanStatus.Failed, result.Status);
        Assert.Contains("API key", result.FailureReason);
    }

    [Theory]
    [InlineData(IdentificationStatus.FpcalcUnavailable, FileScanStatus.Failed, "fpcalc")]
    [InlineData(IdentificationStatus.FingerprintFailed, FileScanStatus.Failed, "Fingerprinting failed")]
    [InlineData(IdentificationStatus.NoMatch, FileScanStatus.NoMatch, "No match")]
    public async Task IdentifyFile_FingerprintFailure_MapsStatusAndReason(
        IdentificationStatus identStatus, FileScanStatus expectedStatus, string reasonFragment)
    {
        // Arrange
        var path = WriteWav("01.wav");
        _metadata.IdentifyByFingerprintAsync(path, Arg.Any<TrackTags>(), "key", Arg.Any<CancellationToken>())
            .Returns(new IdentificationResult(null, identStatus));

        // Act
        var result = await CreateService().IdentifyFileAsync(path, null, forceRescan: false);

        // Assert
        Assert.Equal(expectedStatus, result.Status);
        Assert.Contains(reasonFragment, result.FailureReason);
    }

    // ── Confidence → status + event ──────────────────────────────────────────────

    [Fact]
    public async Task IdentifyFile_ConfidenceBelowMinimum_IsLowConfidence()
    {
        // Arrange — a match below MinimumConfidence (0.8) is surfaced as LowConfidence for review.
        var path = WriteWav("01.wav");
        _metadata.IdentifyByFingerprintAsync(path, Arg.Any<TrackTags>(), "key", Arg.Any<CancellationToken>())
            .Returns(new IdentificationResult(Recording("rec-1", 0.6), IdentificationStatus.Matched));

        // Act
        var result = await CreateService().IdentifyFileAsync(path, null, forceRescan: false);

        // Assert
        Assert.Equal(FileScanStatus.LowConfidence, result.Status);
    }

    [Fact]
    public async Task IdentifyFile_MatchWithRecordingId_PublishesFingerprintedEvent()
    {
        // Arrange
        var path = WriteWav("01.wav");
        _metadata.IdentifyByFingerprintAsync(path, Arg.Any<TrackTags>(), "key", Arg.Any<CancellationToken>())
            .Returns(new IdentificationResult(Recording("rec-published", 0.9), IdentificationStatus.Matched));

        // Act
        await CreateService().IdentifyFileAsync(path, null, forceRescan: false);

        // Assert
        var published = Assert.Single(_bus.Published.OfType<TrackFingerprintedEvent>());
        Assert.Equal("rec-published", published.MbRecordingId);
        Assert.Equal(path, published.FilePath);
    }

    [Fact]
    public async Task IdentifyTracks_InvokesCallbackPerFile()
    {
        // Arrange
        var a = WriteWav("a.wav");
        var b = WriteWav("b.wav");
        _metadata.IdentifyByFingerprintAsync(Arg.Any<string>(), Arg.Any<TrackTags>(), "key", Arg.Any<CancellationToken>())
            .Returns(ci => new IdentificationResult(Recording("rec", 0.9), IdentificationStatus.Matched));
        var results = new List<FileScanResult>();

        // Act
        await CreateService().IdentifyTracksAsync([a, b], null, false, r =>
        {
            lock (results) results.Add(r);
        });

        // Assert
        Assert.Equal(2, results.Count);
    }

    // ── UpdateAlbumDetails (DB) ──────────────────────────────────────────────────

    [Fact]
    public async Task UpdateAlbumDetails_PersistsFields_AggregatesGenres_AndPublishes()
    {
        // Arrange
        var album = new AlbumEntity("Old Name", "Old Artist", 1990);
        using (var scope = _provider.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IAlbumRepository>().AddOrUpdateAsync(album);
        }

        _sidecar.AggregateGenresAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(["Rock", "Indie"]);

        // Act
        await CreateService().UpdateAlbumDetailsAsync(
            album.Id, "New Name", "New Artist", 2005, ["/a.flac", "/b.flac"]);

        // Assert
        using var verify = _provider.CreateScope();
        var loaded = await verify.ServiceProvider.GetRequiredService<IAlbumRepository>().GetAlbumByIdAsync(album.Id);
        Assert.Equal("New Name", loaded!.Name);
        Assert.Equal("New Artist", loaded.Artist);
        Assert.Equal(2005u, loaded.Year);
        Assert.Equal(["Rock", "Indie"], loaded.Genres);
        Assert.Single(_bus.Published.OfType<AlbumUpdatedEvent>());
    }

    [Fact]
    public async Task UpdateAlbumDetails_UnknownAlbum_IsNoOp()
    {
        // Arrange
        _sidecar.AggregateGenresAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns([]);

        // Act — an album id that was never persisted must not throw or publish.
        var unknownId = new AlbumEntity("ghost", "ghost", 2000).Id;
        await CreateService().UpdateAlbumDetailsAsync(unknownId, "X", "Y", 2000, []);

        // Assert
        Assert.Empty(_bus.Published.OfType<AlbumUpdatedEvent>());
    }

}
