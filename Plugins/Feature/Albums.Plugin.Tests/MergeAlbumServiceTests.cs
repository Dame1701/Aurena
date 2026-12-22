// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Models;
using Albums.Plugin.Metadata;
using Albums.Plugin.Tools.MergeAlbum;
using Aurena.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace Albums.Plugin.Tests;

// MergeAlbumService combines tracks from a source album folder plus additional folders into one new
// "{source}_merged" directory, staging into a hidden temp dir first and publishing with an atomic
// rename. It is file IO on plain paths, so these tests run against a throwaway temp root and use the
// real SidecarService so the album/track sidecar read+write interplay is exercised end to end.
public sealed class MergeAlbumServiceTests : IDisposable
{
    private readonly string _root;
    private readonly MergeAlbumService _service = new(new SidecarService(NullLogger<SidecarService>.Instance));

    public MergeAlbumServiceTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"aurena-merge-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    // Creates an album directory under the root with the given audio files and returns its path.
    private string SeedAlbumDir(string name, params string[] fileNames)
    {
        var dir = Path.Combine(_root, name);
        Directory.CreateDirectory(dir);
        foreach (var file in fileNames)
        {
            File.WriteAllText(Path.Combine(dir, file), "audio");
        }

        return dir;
    }

    private static MergeTrackPlan SourceTrack(string dir, string fileName, int trackNumber, string title)
        => new(Path.Combine(dir, fileName), fileName, (uint)trackNumber, 1, title);

    private static MergeTrackPlan AddedTrack(
        string dir, string originalFileName, string newFileName, int trackNumber, string title)
        => new(Path.Combine(dir, originalFileName), newFileName, (uint)trackNumber, 1, title);

    private static MergeRequest Request(
        string source, IReadOnlyList<string> additionalDirs, IReadOnlyList<MergeTrackPlan> tracks,
        string name, string artist, string year)
        => new(source, additionalDirs, name, artist, year, tracks);

    // ── Publish location + atomic rename ─────────────────────────────────────────

    [Fact]
    public async Task Merge_PublishesToMergedSiblingDirectory_AndLeavesNoTempDir()
    {
        // Arrange
        var source = SeedAlbumDir("Album", "01.flac");
        var tracks = new[]
        {
            SourceTrack(source, "01.flac", 1, "One")
        };

        // Act
        var finalDir = await _service.MergeAsync(Request(source, [], tracks, "Album", "Artist", "2000"));

        // Assert
        Assert.Equal(Path.Combine(_root, "Album_merged"), finalDir);
        Assert.True(File.Exists(Path.Combine(finalDir, "01.flac")));
        // No hidden staging dir is left behind.
        Assert.DoesNotContain(Directory.GetDirectories(_root), d => Path.GetFileName(d).Contains("_merge_tmp_"));
    }

    [Fact]
    public async Task Merge_WhenMergedDirExists_AppendsNumericSuffix()
    {
        // Arrange — a "{source}_merged" directory already exists.
        var source = SeedAlbumDir("Album", "01.flac");
        Directory.CreateDirectory(Path.Combine(_root, "Album_merged"));
        var tracks = new[]
        {
            SourceTrack(source, "01.flac", 1, "One")
        };

        // Act
        var finalDir = await _service.MergeAsync(Request(source, [], tracks, "Album", "Artist", "2000"));

        // Assert
        Assert.Equal(Path.Combine(_root, "Album_merged_1"), finalDir);
    }

    // ── Track copy + renaming ────────────────────────────────────────────────────

    [Fact]
    public async Task Merge_SourceTracksKeepName_AddedTracksUseNewFileName()
    {
        // Arrange — one track from the source (keeps its name) and one added track (renamed on copy).
        var source = SeedAlbumDir("Album", "01.flac");
        var extra = SeedAlbumDir("Extra", "bonus.flac");
        var tracks = new[]
        {
            SourceTrack(source, "01.flac", 1, "One"),
            AddedTrack(extra, "bonus.flac", "02 - Bonus.flac", 2, "Bonus")
        };

        // Act
        var finalDir = await _service.MergeAsync(Request(source, [extra], tracks, "Album", "Artist", "2000"));

        // Assert
        Assert.True(File.Exists(Path.Combine(finalDir, "01.flac"))); // source name preserved
        Assert.True(File.Exists(Path.Combine(finalDir, "02 - Bonus.flac"))); // added track renamed
    }

    [Fact]
    public async Task Merge_ReportsProgressPerTrack()
    {
        // Arrange
        var source = SeedAlbumDir("Album", "01.flac", "02.flac");
        var tracks = new[]
        {
            SourceTrack(source, "01.flac", 1, "One"),
            SourceTrack(source, "02.flac", 2, "Two")
        };
        var progress = new RecordingProgress();

        // Act
        await _service.MergeAsync(Request(source, [], tracks, "Album", "Artist", "2000"), progress);

        // Assert
        Assert.Equal(2, progress.Reports.Count);
        Assert.All(progress.Reports, r => Assert.Equal(2, r.Total));
    }

    // ── Sidecars ─────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Merge_WritesAlbumSidecarWithSuppliedMetadata()
    {
        // Arrange
        var source = SeedAlbumDir("Album", "01.flac", "02.flac");
        var tracks = new[]
        {
            SourceTrack(source, "01.flac", 1, "One"),
            SourceTrack(source, "02.flac", 2, "Two")
        };

        // Act
        var finalDir = await _service.MergeAsync(Request(source, [], tracks, "Greatest Hits", "The Band", "1999"));

        // Assert
        var albumSidecar = await new SidecarService(NullLogger<SidecarService>.Instance).ReadAlbumAsync(finalDir);
        Assert.NotNull(albumSidecar);
        Assert.Equal("Greatest Hits", albumSidecar!.ReleaseName);
        Assert.Equal("The Band", albumSidecar.ArtistName);
        Assert.Equal("1999", albumSidecar.ReleaseDate);
        Assert.Equal(2, albumSidecar.TotalTracks);
    }

    [Fact]
    public async Task Merge_WritesPerTrackSidecarWithNumberingAndTitle()
    {
        // Arrange
        var source = SeedAlbumDir("Album", "01.flac");
        var tracks = new[]
        {
            SourceTrack(source, "01.flac", 5, "Fifth Song")
        };

        // Act
        var finalDir = await _service.MergeAsync(Request(source, [], tracks, "Album", "Artist", "2000"));

        // Assert
        var trackSidecar = await new SidecarService(NullLogger<SidecarService>.Instance).ReadAsync(Path.Combine(finalDir, "01.flac"));
        Assert.NotNull(trackSidecar);
        Assert.Equal(5u, trackSidecar!.TrackNumber);
        Assert.Equal(1u, trackSidecar.DiscNumber);
        Assert.Equal("Fifth Song", trackSidecar.Title);
    }

    [Fact]
    public async Task Merge_CopiesExistingTrackSidecarThenOverlaysEdits()
    {
        // Arrange — the source track already has a sidecar with a fingerprinted MB id, which must be
        // preserved through the merge (only numbering/title are overlaid).
        var source = SeedAlbumDir("Album", "01.flac");
        await new SidecarService(NullLogger<SidecarService>.Instance).WriteAsync(Path.Combine(source, "01.flac"),
            new TrackSidecar
            {
                MbRecordingId = "rec-keep",
                Title = "Old",
                Genres = ["Rock"]
            });
        var tracks = new[]
        {
            SourceTrack(source, "01.flac", 3, "New Title")
        };

        // Act
        var finalDir = await _service.MergeAsync(Request(source, [], tracks, "Album", "Artist", "2000"));

        // Assert
        var sidecar = await new SidecarService(NullLogger<SidecarService>.Instance).ReadAsync(Path.Combine(finalDir, "01.flac"));
        Assert.Equal("rec-keep", sidecar!.MbRecordingId); // preserved from the copied sidecar
        Assert.Equal(["Rock"], sidecar.Genres); // preserved
        Assert.Equal("New Title", sidecar.Title); // overlaid
        Assert.Equal(3u, sidecar.TrackNumber); // overlaid
    }

    // ── Artwork ──────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Merge_CopiesArtworkFromSource()
    {
        // Arrange
        var source = SeedAlbumDir("Album", "01.flac");
        await File.WriteAllTextAsync(FileTypes.CreateArtworkFilename(source), "jpeg");
        var tracks = new[]
        {
            SourceTrack(source, "01.flac", 1, "One")
        };

        // Act
        var finalDir = await _service.MergeAsync(Request(source, [], tracks, "Album", "Artist", "2000"));

        // Assert
        Assert.True(File.Exists(FileTypes.CreateArtworkFilename(finalDir)));
    }

    [Fact]
    public async Task Merge_FallsBackToAdditionalDirArtwork_WhenSourceHasNone()
    {
        // Arrange — the source has no artwork, but an additional dir does.
        var source = SeedAlbumDir("Album", "01.flac");
        var extra = SeedAlbumDir("Extra", "bonus.flac");
        await File.WriteAllTextAsync(FileTypes.CreateArtworkFilename(extra), "jpeg");
        var tracks = new[]
        {
            SourceTrack(source, "01.flac", 1, "One"),
            AddedTrack(extra, "bonus.flac", "02 - Bonus.flac", 2, "Bonus")
        };

        // Act
        var finalDir = await _service.MergeAsync(Request(source, [extra], tracks, "Album", "Artist", "2000"));

        // Assert
        Assert.True(File.Exists(FileTypes.CreateArtworkFilename(finalDir)));
    }

    // ── Failure cleanup ──────────────────────────────────────────────────────────

    [Fact]
    public async Task Merge_OnCopyFailure_RemovesStagingDir_AndThrows()
    {
        // Arrange — a track points at a file that does not exist, so the copy throws mid-merge.
        var source = SeedAlbumDir("Album", "01.flac");
        var tracks = new[]
        {
            SourceTrack(source, "01.flac", 1, "One"),
            SourceTrack(source, "missing.flac", 2, "Missing") // no such file
        };

        // Act / Assert
        await Assert.ThrowsAsync<FileNotFoundException>(() =>
            _service.MergeAsync(Request(source, [], tracks, "Album", "Artist", "2000")));
        // No staging dir and no published dir are left behind.
        Assert.DoesNotContain(Directory.GetDirectories(_root), d => Path.GetFileName(d).Contains("_merge_tmp_"));
        Assert.False(Directory.Exists(Path.Combine(_root, "Album_merged")));
    }

    // Synchronous IProgress that records every report.
    private sealed class RecordingProgress : IProgress<MergeProgressReport>
    {
        public List<MergeProgressReport> Reports { get; } = [];

        public void Report(MergeProgressReport value)
        {
            Reports.Add(value);
        }
    }
}