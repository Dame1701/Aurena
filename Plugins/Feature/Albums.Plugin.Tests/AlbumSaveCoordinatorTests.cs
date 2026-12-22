// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Albums;
using Albums.Plugin.MediaScan;
using Albums.Plugin.Metadata;
using Albums.Plugin.Search;
using Albums.Plugin.Tracks;
using Aurena.Core;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using AlbumEntity = Albums.Plugin.Data.Models.Album;
using AlbumSnapshot = Albums.Plugin.Data.Models.AlbumSnapshot;
using TrackEntity = Albums.Plugin.Data.Models.AlbumTrack;
using AlbumSidecar = Albums.Plugin.Metadata.AlbumSidecar;
using TrackSidecar = Albums.Plugin.Metadata.TrackSidecar;

namespace Albums.Plugin.Tests;

// AlbumSaveCoordinator is the metadata half of a save: write per-track + album sidecars, then update the DB
// in one version-gated transaction (the folder move is a separate relocation workflow the caller enqueues,
// §12.2). Observable behaviour is asserted directly — sidecars are written to disk via the REAL SidecarService
// and read back. Only the DB/pool collaborators (no observable state of their own here) are substituted.
public sealed class AlbumSaveCoordinatorTests : IDisposable
{
    private readonly string _indexRoot;
    private readonly IMediaPoolService _mediaPool = Substitute.For<IMediaPoolService>();
    private readonly MediaPool _pool;
    private readonly string _root;
    private readonly SearchService _search;
    private readonly SidecarService _sidecar = new(NullLogger<SidecarService>.Instance);
    private readonly IAlbumEditStore _trackId = Substitute.For<IAlbumEditStore>();

    public AlbumSaveCoordinatorTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"aurena-save-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);
        _pool = new MediaPool
        {
            Id = MediaPoolId.Generate(),
            Name = "Main",
            RootPath = _root
        };
        _mediaPool.GetAllAsync().Returns([_pool]);
        _indexRoot = Path.Combine(Path.GetTempPath(), $"aurena-save-idx-{Guid.NewGuid():N}");
        _search = new SearchService(_indexRoot);
    }

    public void Dispose()
    {
        _search.Dispose();
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }

        if (Directory.Exists(_indexRoot))
        {
            Directory.Delete(_indexRoot, true);
        }
    }

    private AlbumSaveCoordinator CreateCoordinator()
        => new(_mediaPool, _sidecar, _trackId, _search);

    // A snapshot for a track whose audio file lives under the pool at the given relative path.
    private TrackSaveSnapshot Snapshot(
        string relativePath, string editName, int editIndex, TrackSidecar? sidecar)
    {
        var abs = Path.Combine(_root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(abs)!);
        File.WriteAllText(abs, "audio");
        return new TrackSaveSnapshot(
            TrackId.Generate(), _pool.Id, relativePath, 1, editName, editIndex, sidecar);
    }

    private AlbumSaveRequest Request(
        IReadOnlyList<TrackSaveSnapshot> snapshots,
        string name = "Album",
        string artist = "Artist",
        uint year = 2000,
        AlbumEntity? album = null,
        AlbumSidecar? proposed = null,
        AlbumSidecar? original = null)
        => new(snapshots, name, artist, year, album?.Id, album?.Version ?? Guid.Empty, proposed, original);

    // ── Track sidecar writing ────────────────────────────────────────────────────

    [Fact]
    public async Task Execute_WritesTrackSidecar_WithEditedTitleAndParsedTrackNumber()
    {
        // Arrange
        var snap = Snapshot("Artist/Album/01.flac", "New Title", 7,
            new TrackSidecar
            {
                MbRecordingId = "rec-1",
                Title = "Old",
                TrackNumber = 1,
                DiscNumber = 1
            });

        // Act
        await CreateCoordinator().ExecuteAsync(Request([snap]));

        // Assert — the sidecar on disk carries the edited title and the parsed index.
        var written = await _sidecar.ReadAsync(Path.Combine(_root, "Artist/Album/01.flac"));
        Assert.NotNull(written);
        Assert.Equal("New Title", written!.Title);
        Assert.Equal(7u, written.TrackNumber);
        Assert.Equal("rec-1", written.MbRecordingId); // preserved from the snapshot sidecar
    }

    [Fact]
    public async Task Execute_PassesSidecarRecordingId_ToTrackDetailsDbUpdate()
    {
        // The recording id from the sidecar must reach the DB track update — otherwise a fingerprinted
        // track reads back with a null MbRecordingId and the view-mode badge never shows.
        var album = new AlbumEntity("Album", "Artist", 2000);
        var snap = Snapshot("Artist/Album/01.flac", "New Title", 1,
            new TrackSidecar
            {
                MbRecordingId = "rec-99",
                DiscNumber = 1
            });

        // Act
        await CreateCoordinator().ExecuteAsync(Request([snap], album: album));

        // Assert — the consolidated album save carried the sidecar's recording id on the track's update.
        await _trackId.Received(1).SaveAlbumEditAsync(
            album.Id, "Album", "Artist", 2000u, Arg.Any<IReadOnlyList<string>>(),
            Arg.Is<IReadOnlyList<TrackDetailUpdate>>(updates =>
                updates.Any(u => u.TrackId == snap.Id && u.Name == "New Title" && u.Index == 1
                                 && u.DiscNumber == snap.DiscNumber && u.MbRecordingId == "rec-99")),
            Arg.Any<IReadOnlyDictionary<TrackId, string>?>(), album.Version, Arg.Any<string?>(),
            CancellationToken.None);
    }

    [Fact]
    public async Task Execute_SkipsSnapshotsWithNoSidecar()
    {
        // Arrange — a snapshot with a null sidecar is not written.
        var snap = Snapshot("Artist/Album/01.flac", "Title", 1, null);

        // Act
        await CreateCoordinator().ExecuteAsync(Request([snap]));

        // Assert — no per-track sidecar exists for the skipped snapshot.
        Assert.Null(await _sidecar.ReadAsync(Path.Combine(_root, "Artist/Album/01.flac")));
    }

    // ── Album sidecar writing ────────────────────────────────────────────────────

    [Fact]
    public async Task Execute_WritesAlbumSidecar_WithCollectionDetails_AndReturnsIt()
    {
        // Arrange
        var snap = Snapshot("Artist/Album/01.flac", "T", 1, new TrackSidecar
        {
            DiscNumber = 1
        });

        // Act
        var result = await CreateCoordinator().ExecuteAsync(Request([snap], "Greatest Hits", "The Band", 1991));

        // Assert — both the returned sidecar and the one on disk reflect the collection details.
        Assert.NotNull(result.WrittenAlbumSidecar);
        Assert.Equal("Greatest Hits", result.WrittenAlbumSidecar!.ReleaseName);
        Assert.Equal("The Band", result.WrittenAlbumSidecar.ArtistName);
        Assert.Equal("1991", result.WrittenAlbumSidecar.ReleaseDate);

        var onDisk = await _sidecar.ReadAlbumAsync(Path.Combine(_root, "Artist/Album"));
        Assert.Equal("Greatest Hits", onDisk!.ReleaseName);
    }

    [Fact]
    public async Task Execute_PrefersProposedAlbumSidecar_OverOriginal()
    {
        // Arrange — the proposed sidecar's MB ids should carry through (proposed wins over original).
        var snap = Snapshot("Artist/Album/01.flac", "T", 1, new TrackSidecar
        {
            DiscNumber = 1
        });
        var proposed = new AlbumSidecar
        {
            MbReleaseGroupId = "rg-proposed"
        };
        var original = new AlbumSidecar
        {
            MbReleaseGroupId = "rg-original"
        };

        // Act
        var result = await CreateCoordinator().ExecuteAsync(Request([snap], proposed: proposed, original: original));

        // Assert
        Assert.Equal("rg-proposed", result.WrittenAlbumSidecar!.MbReleaseGroupId);
    }

    [Fact]
    public async Task Execute_YearZero_LeavesReleaseDateUnchanged()
    {
        // Arrange — a 0 year must not overwrite an existing release date with "0".
        var snap = Snapshot("Artist/Album/01.flac", "T", 1, new TrackSidecar
        {
            DiscNumber = 1
        });
        var original = new AlbumSidecar
        {
            ReleaseDate = "1985"
        };

        // Act
        var result = await CreateCoordinator().ExecuteAsync(Request([snap], year: 0, original: original));

        // Assert
        Assert.Equal("1985", result.WrittenAlbumSidecar!.ReleaseDate);
    }

    [Fact]
    public async Task Execute_NoPooledSnapshots_WritesNoAlbumSidecar()
    {
        // Arrange — a snapshot whose pool is unknown yields no album directory, so nothing is written.
        var snap = new TrackSaveSnapshot(
            TrackId.Generate(), MediaPoolId.Generate(), "x/01.flac", 1, "T", 1,
            new TrackSidecar
            {
                DiscNumber = 1
            });

        // Act
        var result = await CreateCoordinator().ExecuteAsync(Request([snap]));

        // Assert
        Assert.Null(result.WrittenAlbumSidecar);
    }

    // ── Search re-index ──────────────────────────────────────────────────────────

    [Fact]
    public async Task Execute_ReindexesTrack_SoEditedTitleIsSearchable()
    {
        // Arrange — a track indexed under its scan-time name, then renamed in the editor. Without a
        // re-index the search index keeps the old name and the new title is unfindable.
        var album = new AlbumEntity("Music for the Jilted Generation", "The Prodigy", 1994);
        var track = new TrackEntity("Prodigy/Jilted/02.flac")
        {
            Name = "Track 02",
            Index = 2,
            MediaPoolId = _pool.Id
        };
        album.Tracks.Add(track);
        _search.AddTracksToSearchIndex([(track, AlbumSnapshot.From(album))]);

        var snap = new TrackSaveSnapshot(track.Id, _pool.Id, "Prodigy/Jilted/02.flac", 1,
            "No Good (Start the Dance)", 2, new TrackSidecar
            {
                DiscNumber = 1
            });

        // Act
        await CreateCoordinator().ExecuteAsync(Request([snap], album: album));

        // Assert — the new title is searchable and the stale scan-time name no longer is.
        Assert.Contains((track.Id, album.Id), _search.SearchTracks("No Good (Start the Dance)"));
        Assert.Contains((track.Id, album.Id), _search.SearchTracks("Start the Dance"));
        Assert.DoesNotContain((track.Id, album.Id), _search.SearchTracks("Track 02"));
    }

    [Fact]
    public async Task Execute_ReindexesAlbum_SoEditedNameIsSearchable()
    {
        // Arrange — an album renamed in the editor must become findable under its new name.
        var album = new AlbumEntity("Untitled Bootleg", "Artist", 2000);
        _search.AddAlbumsToSearchIndex(AlbumSnapshot.From(album));
        var snap = Snapshot("Artist/Album/01.flac", "T", 1, new TrackSidecar
        {
            DiscNumber = 1
        });

        // Act
        await CreateCoordinator().ExecuteAsync(Request([snap], "Definitely Maybe", album: album));

        // Assert — found under the new name; the distinctive old word no longer matches.
        Assert.Contains(album.Id, _search.SearchAlbums("Definitely Maybe"));
        Assert.DoesNotContain(album.Id, _search.SearchAlbums("Bootleg"));
    }

    // ── Failed commit ────────────────────────────────────────────────────────────

    [Fact]
    public Task Execute_CommitFailed_ReportsFailed_AndDoesNotReindex()
        => AssertFailedAndNotReindexedWhenCommitReturns(AlbumUpdateOutcome.Failed);

    [Fact]
    public Task Execute_AlbumVanishedDuringCommit_ReportsFailed_AndDoesNotReindex()
        => AssertFailedAndNotReindexedWhenCommitReturns(AlbumUpdateOutcome.NotFound);

    // The outcome enum is internal, so a helper keeps it out of the public test signatures.
    private async Task AssertFailedAndNotReindexedWhenCommitReturns(AlbumUpdateOutcome outcome)
    {
        // Arrange — the DB write failed (or the album vanished), so the edited name must not reach search.
        var album = new AlbumEntity("Untitled Bootleg", "Artist", 2000);
        _search.AddAlbumsToSearchIndex(AlbumSnapshot.From(album));
        var snap = Snapshot("Artist/Album/01.flac", "T", 1, new TrackSidecar
        {
            DiscNumber = 1
        });
        _trackId.SaveAlbumEditAsync(
                Arg.Any<AlbumId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<uint>(),
                Arg.Any<IReadOnlyList<string>>(), Arg.Any<IReadOnlyList<TrackDetailUpdate>>(),
                Arg.Any<IReadOnlyDictionary<TrackId, string>?>(), Arg.Any<Guid>(), Arg.Any<string?>(),
                Arg.Any<CancellationToken>())
            .Returns(outcome);

        // Act
        var result = await CreateCoordinator().ExecuteAsync(Request([snap], "Definitely Maybe", album: album));

        // Assert
        Assert.Equal(AlbumSaveStatus.Failed, result.Status);
        Assert.DoesNotContain(album.Id, _search.SearchAlbums("Definitely Maybe"));
    }

    [Fact]
    public Task Execute_CommitFailed_LeavesNoSidecarsOnDisk()
        => AssertNoSidecarsWhenCommitReturns(AlbumUpdateOutcome.Failed);

    [Fact]
    public Task Execute_CommitConflicted_LeavesNoSidecarsOnDisk()
        => AssertNoSidecarsWhenCommitReturns(AlbumUpdateOutcome.Conflict);

    private async Task AssertNoSidecarsWhenCommitReturns(AlbumUpdateOutcome outcome)
    {
        // Arrange — the database write is rejected, so the edit never happened: the sidecars beside the
        // audio must not carry it either, or they would disagree with the database until the next rescan.
        var album = new AlbumEntity("Album", "Artist", 2000);
        var snap = Snapshot("Artist/Album/01.flac", "Edited", 1, new TrackSidecar
        {
            DiscNumber = 1
        });
        _trackId.SaveAlbumEditAsync(
                Arg.Any<AlbumId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<uint>(),
                Arg.Any<IReadOnlyList<string>>(), Arg.Any<IReadOnlyList<TrackDetailUpdate>>(),
                Arg.Any<IReadOnlyDictionary<TrackId, string>?>(), Arg.Any<Guid>(), Arg.Any<string?>(),
                Arg.Any<CancellationToken>())
            .Returns(outcome);

        // Act
        await CreateCoordinator().ExecuteAsync(Request([snap], "Renamed", album: album));

        // Assert
        Assert.Null(await _sidecar.ReadAsync(Path.Combine(_root, "Artist/Album/01.flac")));
        Assert.Null(await _sidecar.ReadAlbumAsync(Path.Combine(_root, "Artist/Album")));
    }
}
