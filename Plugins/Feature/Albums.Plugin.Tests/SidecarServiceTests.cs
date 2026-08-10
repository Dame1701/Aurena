// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Models;
using Albums.Plugin.Metadata;
using Aurena.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace Albums.Plugin.Tests;

// SidecarService persists per-track and per-album metadata as JSON sidecars under a .metadata folder
// next to the media. It is pure file IO on plain paths, so these tests drive it against a throwaway
// temp directory: round-trips, the missing-file / corrupt-JSON null paths, the tags→sidecar mapping
// rules, and the genre-frequency aggregation.
public sealed class SidecarServiceTests : IDisposable
{
    private readonly SidecarService _service = new(NullLogger<SidecarService>.Instance);
    private readonly string _tempDir;

    public SidecarServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"aurena-sidecar-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, true);
        }
    }

    // A track file path inside the temp dir (the file itself need not exist — only its directory and
    // name drive where the sidecar lands).
    private string TrackPath(string fileName = "01.flac")
        => Path.Combine(_tempDir, fileName);

    private string TrackSidecarPath(string fileName = "01.flac")
        => Path.Combine(_tempDir, FileTypes.MetadataStoreName, $"{fileName}.json");

    // ── Track round-trip ─────────────────────────────────────────────────────────

    [Fact]
    public async Task WriteThenRead_RoundTripsTrackSidecar()
    {
        // Arrange
        var sidecar = new TrackSidecar
        {
            MbRecordingId = "rec-1",
            Title = "Song",
            TrackNumber = 3,
            DiscNumber = 1,
            Confidence = 0.95,
            Genres = ["Rock", "Pop"]
        };

        // Act
        await _service.WriteAsync(TrackPath(), sidecar);
        var loaded = await _service.ReadAsync(TrackPath());

        // Assert
        Assert.NotNull(loaded);
        Assert.Equal("rec-1", loaded!.MbRecordingId);
        Assert.Equal("Song", loaded.Title);
        Assert.Equal(3u, loaded.TrackNumber);
        Assert.Equal(["Rock", "Pop"], loaded.Genres);
    }

    [Fact]
    public async Task Read_MissingFile_ReturnsNull()
        => Assert.Null(await _service.ReadAsync(TrackPath("nope.flac")));

    [Fact]
    public async Task Read_CorruptJson_ReturnsNull()
    {
        // Arrange — write garbage where the sidecar would live.
        Directory.CreateDirectory(Path.Combine(_tempDir, FileTypes.MetadataStoreName));
        await File.WriteAllTextAsync(TrackSidecarPath(), "{ this is not valid json");

        // Act / Assert — a corrupt sidecar is swallowed and treated as absent.
        Assert.Null(await _service.ReadAsync(TrackPath()));
    }

    // ── Baseline mapping ─────────────────────────────────────────────────────────

    [Fact]
    public async Task WriteBaseline_DefaultsDiscNumberToOne_WhenTagsHaveNone()
    {
        // Arrange
        var tags = Tags(0);

        // Act
        await _service.WriteBaselineAsync(TrackPath(), tags);
        var loaded = await _service.ReadAsync(TrackPath());

        // Assert
        Assert.Equal(1u, loaded!.DiscNumber);
    }

    [Fact]
    public async Task WriteBaseline_KeepsDiscNumber_WhenPositive()
    {
        // Arrange
        var tags = Tags(2);

        // Act
        await _service.WriteBaselineAsync(TrackPath(), tags);
        var loaded = await _service.ReadAsync(TrackPath());

        // Assert
        Assert.Equal(2u, loaded!.DiscNumber);
    }

    // ── ReadAsRecording ──────────────────────────────────────────────────────────

    [Fact]
    public async Task ReadAsRecording_NoMbRecordingId_ReturnsNull()
    {
        // Arrange — a sidecar without a recording id cannot be a MusicBrainz recording.
        await _service.WriteAsync(TrackPath(), new TrackSidecar
        {
            Title = "X",
            MbRecordingId = ""
        });

        // Act / Assert
        Assert.Null(await _service.ReadAsRecordingAsync(TrackPath()));
    }

    [Fact]
    public async Task ReadAsRecording_MapsSidecarFields()
    {
        // Arrange
        await _service.WriteAsync(TrackPath(), new TrackSidecar
        {
            MbRecordingId = "rec-9",
            Title = "Mapped",
            TrackNumber = 5,
            Confidence = 0.7,
            Genres = ["Jazz"]
        });

        // Act
        var recording = await _service.ReadAsRecordingAsync(TrackPath());

        // Assert
        Assert.NotNull(recording);
        Assert.Equal("rec-9", recording!.MbRecordingId);
        Assert.Equal("Mapped", recording.Title);
        Assert.Equal(5, recording.TrackNumber);
        Assert.Equal(["Jazz"], recording.Genres);
    }

    // ── Album sidecar ────────────────────────────────────────────────────────────

    [Fact]
    public async Task WriteThenRead_RoundTripsAlbumSidecar()
    {
        // Arrange
        var sidecar = new AlbumSidecar
        {
            MbReleaseGroupId = "rg-1",
            ReleaseName = "Album",
            ArtistName = "Artist",
            TotalTracks = 10,
            Genres = ["Indie"]
        };

        // Act
        await _service.WriteAlbumAsync(_tempDir, sidecar);
        var loaded = await _service.ReadAlbumAsync(_tempDir);

        // Assert
        Assert.NotNull(loaded);
        Assert.Equal("Album", loaded!.ReleaseName);
        Assert.Equal(10, loaded.TotalTracks);
        Assert.Equal(["Indie"], loaded.Genres);
    }

    [Fact]
    public async Task ReadAlbum_MissingFile_ReturnsNull()
        => Assert.Null(await _service.ReadAlbumAsync(_tempDir));

    [Fact]
    public async Task WriteAlbumBaseline_StringifiesYear_AndIsEmptyWhenZero()
    {
        // Act — a real year is rendered as a string; a zero year leaves the date empty.
        await _service.WriteAlbumBaselineAsync(_tempDir, Tags(year: 1994));
        var withYear = await _service.ReadAlbumAsync(_tempDir);
        await _service.WriteAlbumBaselineAsync(_tempDir, Tags(year: 0));
        var withoutYear = await _service.ReadAlbumAsync(_tempDir);

        // Assert
        Assert.Equal("1994", withYear!.ReleaseDate);
        Assert.Equal(string.Empty, withoutYear!.ReleaseDate);
    }

    [Fact]
    public async Task WriteAlbumFromCandidate_MapsCandidateAndGenres()
    {
        // Arrange
        var candidate = new ReleaseCandidate(
            "rel-1", "Candidate Album", "Candidate Artist", 1, 1, 12,
            "2001-05-01", "Official", "GB", "rg-7",
            default, [], "2001-01-01");

        // Act
        await _service.WriteAlbumFromCandidateAsync(_tempDir, candidate, ["Electronic", "Ambient"]);
        var loaded = await _service.ReadAlbumAsync(_tempDir);

        // Assert
        Assert.Equal("rg-7", loaded!.MbReleaseGroupId);
        Assert.Equal("Candidate Album", loaded.ReleaseName);
        Assert.Equal(12, loaded.TotalTracks);
        Assert.Equal("2001-01-01", loaded.OriginalReleaseDate); // from ReleaseGroupFirstReleaseDate
        Assert.Equal(["Electronic", "Ambient"], loaded.Genres);
    }

    // ── Genre aggregation ────────────────────────────────────────────────────────

    [Fact]
    public async Task AggregateGenres_OrdersByFrequencyDescending()
    {
        // Arrange — Rock appears on 3 tracks, Pop on 1.
        await _service.WriteAsync(TrackPath("a.flac"), Sidecar("Rock", "Pop"));
        await _service.WriteAsync(TrackPath("b.flac"), Sidecar("Rock"));
        await _service.WriteAsync(TrackPath("c.flac"), Sidecar("Rock"));

        // Act
        var genres = await _service.AggregateGenresAsync(
            [TrackPath("a.flac"), TrackPath("b.flac"), TrackPath("c.flac")]);

        // Assert
        Assert.Equal(["Rock", "Pop"], genres);
    }

    [Fact]
    public async Task AggregateGenres_IsCaseInsensitive_AndKeepsFirstCasing()
    {
        // Arrange
        await _service.WriteAsync(TrackPath("a.flac"), Sidecar("Rock"));
        await _service.WriteAsync(TrackPath("b.flac"), Sidecar("rock"));

        // Act
        var genres = await _service.AggregateGenresAsync([TrackPath("a.flac"), TrackPath("b.flac")]);

        // Assert — the two casings collapse into one entry.
        Assert.Single(genres);
        Assert.Equal("Rock", genres[0]);
    }

    [Fact]
    public async Task AggregateGenres_IgnoresPathsWithoutSidecars()
    {
        // Arrange — only one of the two paths has a sidecar.
        await _service.WriteAsync(TrackPath("a.flac"), Sidecar("Soul"));

        // Act
        var genres = await _service.AggregateGenresAsync([TrackPath("a.flac"), TrackPath("missing.flac")]);

        // Assert
        Assert.Equal(["Soul"], genres);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────────

    private static TrackTags Tags(uint disc = 1, uint year = 2000)
        => new("Title", "Artist", "Album", year, 1, disc, "mb-rec", [
            "Genre"
        ]);

    private static TrackSidecar Sidecar(params string[] genres)
        => new()
        {
            Genres = [..genres]
        };
}