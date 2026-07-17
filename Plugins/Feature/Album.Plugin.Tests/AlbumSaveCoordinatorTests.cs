using Album.Plugin.Albums;
using Album.Plugin.MediaScan;
using Album.Plugin.Metadata;
using Album.Plugin.Search;
using Album.Plugin.Tracks;
using Aurena.Core;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using AlbumEntity = Album.Plugin.Data.Models.Album;
using AlbumSnapshot = Album.Plugin.Data.Models.AlbumSnapshot;
using TrackEntity = Album.Plugin.Data.Models.AlbumTrack;
using AlbumSidecar = Album.Plugin.Data.Models.AlbumSidecar;
using TrackSidecar = Album.Plugin.Data.Models.TrackSidecar;

namespace Album.Plugin.Tests;

// AlbumSaveCoordinator orchestrates a save: write per-track + album sidecars, optionally move the
// folder (re-pointing track paths), update the DB, and queue the old folder for deletion. Observable
// behaviour is asserted directly — sidecars are written to disk via the REAL SidecarService and read
// back; the progress reporter's stage sequence is captured; the album entity's track paths are checked
// after a move. Only the DB/pool/folder-move collaborators (no observable state of their own here) are
// substituted.
public sealed class AlbumSaveCoordinatorTests : IDisposable
{
    private readonly List<string> _events = [];
    private readonly IAlbumFolderSyncService _folderSync = Substitute.For<IAlbumFolderSyncService>();
    private readonly string _indexRoot;
    private readonly IMediaPoolService _mediaPool = Substitute.For<IMediaPoolService>();
    private readonly MediaPool _pool;
    private readonly ISaveAlbumProgressReporter _reporter = Substitute.For<ISaveAlbumProgressReporter>();
    private readonly string _root;
    private readonly SearchService _search;
    private readonly SidecarService _sidecar = new(NullLogger<SidecarService>.Instance);
    private readonly ITrackIdentificationService _trackId = Substitute.For<ITrackIdentificationService>();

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

        // Capture the reporter's stage transitions as a flat, assertable sequence (begin/complete/fail).
        _reporter.When(r => r.BeginStage(Arg.Any<SaveAlbumStage>()))
            .Do(ci => _events.Add($"begin:{ci.Arg<SaveAlbumStage>()}"));
        _reporter.When(r => r.CompleteStage(Arg.Any<SaveAlbumStage>()))
            .Do(ci => _events.Add($"complete:{ci.Arg<SaveAlbumStage>()}"));
        _reporter.When(r => r.FailStage(Arg.Any<SaveAlbumStage>(), Arg.Any<string>()))
            .Do(ci => _events.Add($"fail:{ci.ArgAt<SaveAlbumStage>(0)}:{ci.ArgAt<string>(1)}"));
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
        => new(_mediaPool, _sidecar, _folderSync, _trackId, _search);

    // A snapshot for a track whose audio file lives under the pool at the given relative path.
    private TrackSaveSnapshot Snapshot(
        string relativePath, string editName, string editIndex, TrackSidecar? sidecar)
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
        bool hasFolderMove = false,
        AlbumEntity? album = null,
        AlbumSidecar? proposed = null,
        AlbumSidecar? original = null)
        => new(
            snapshots, name, artist, year, hasFolderMove, snapshots.Count, album, proposed, original);

    // ── Track sidecar writing ────────────────────────────────────────────────────

    [Fact]
    public async Task Execute_WritesTrackSidecar_WithEditedTitleAndParsedTrackNumber()
    {
        // Arrange
        var snap = Snapshot("Artist/Album/01.flac", "New Title", "7",
            new TrackSidecar
            {
                MbRecordingId = "rec-1",
                Title = "Old",
                TrackNumber = 1,
                DiscNumber = 1
            });

        // Act
        await CreateCoordinator().ExecuteAsync(_reporter, Request([snap]));

        // Assert — the sidecar on disk carries the edited title and the parsed index.
        var written = await _sidecar.ReadAsync(Path.Combine(_root, "Artist/Album/01.flac"));
        Assert.NotNull(written);
        Assert.Equal("New Title", written!.Title);
        Assert.Equal(7u, written.TrackNumber);
        Assert.Equal("rec-1", written.MbRecordingId); // preserved from the snapshot sidecar
    }

    [Fact]
    public async Task Execute_NonNumericIndex_KeepsSidecarTrackNumber()
    {
        // Arrange — a non-numeric edit index falls back to the sidecar's existing track number.
        var snap = Snapshot("Artist/Album/01.flac", "Title", "A-side",
            new TrackSidecar
            {
                TrackNumber = 4,
                DiscNumber = 1
            });

        // Act
        await CreateCoordinator().ExecuteAsync(_reporter, Request([snap]));

        // Assert
        var written = await _sidecar.ReadAsync(Path.Combine(_root, "Artist/Album/01.flac"));
        Assert.Equal(4u, written!.TrackNumber);
    }

    [Fact]
    public async Task Execute_PassesSidecarRecordingId_ToTrackDetailsDbUpdate()
    {
        // The recording id from the sidecar must reach the DB track update — otherwise a fingerprinted
        // track reads back with a null MbRecordingId and the view-mode badge never shows.
        var album = new AlbumEntity("Album", "Artist", 2000);
        var snap = Snapshot("Artist/Album/01.flac", "New Title", "1",
            new TrackSidecar
            {
                MbRecordingId = "rec-99",
                DiscNumber = 1
            });

        // Act
        await CreateCoordinator().ExecuteAsync(_reporter, Request([snap], album: album));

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
        var snap = Snapshot("Artist/Album/01.flac", "Title", "1", null);

        // Act
        await CreateCoordinator().ExecuteAsync(_reporter, Request([snap]));

        // Assert — no per-track sidecar exists for the skipped snapshot.
        Assert.Null(await _sidecar.ReadAsync(Path.Combine(_root, "Artist/Album/01.flac")));
    }

    // ── Album sidecar writing ────────────────────────────────────────────────────

    [Fact]
    public async Task Execute_WritesAlbumSidecar_WithCollectionDetails_AndReturnsIt()
    {
        // Arrange
        var snap = Snapshot("Artist/Album/01.flac", "T", "1", new TrackSidecar
        {
            DiscNumber = 1
        });

        // Act
        var result = await CreateCoordinator().ExecuteAsync(
            _reporter, Request([snap], "Greatest Hits", "The Band", 1991));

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
        var snap = Snapshot("Artist/Album/01.flac", "T", "1", new TrackSidecar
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
        var result = await CreateCoordinator().ExecuteAsync(
            _reporter, Request([snap], proposed: proposed, original: original));

        // Assert
        Assert.Equal("rg-proposed", result.WrittenAlbumSidecar!.MbReleaseGroupId);
    }

    [Fact]
    public async Task Execute_YearZero_LeavesReleaseDateUnchanged()
    {
        // Arrange — a 0 year must not overwrite an existing release date with "0".
        var snap = Snapshot("Artist/Album/01.flac", "T", "1", new TrackSidecar
        {
            DiscNumber = 1
        });
        var original = new AlbumSidecar
        {
            ReleaseDate = "1985"
        };

        // Act
        var result = await CreateCoordinator().ExecuteAsync(
            _reporter, Request([snap], year: 0, original: original));

        // Assert
        Assert.Equal("1985", result.WrittenAlbumSidecar!.ReleaseDate);
    }

    [Fact]
    public async Task Execute_NoPooledSnapshots_WritesNoAlbumSidecar()
    {
        // Arrange — a snapshot whose pool is unknown yields no album directory, so nothing is written.
        var snap = new TrackSaveSnapshot(
            TrackId.Generate(), MediaPoolId.Generate(), "x/01.flac", 1, "T", "1",
            new TrackSidecar
            {
                DiscNumber = 1
            });

        // Act
        var result = await CreateCoordinator().ExecuteAsync(_reporter, Request([snap]));

        // Assert
        Assert.Null(result.WrittenAlbumSidecar);
    }

    // ── Progress reporting (no move) ─────────────────────────────────────────────

    [Fact]
    public async Task Execute_NoFolderMove_ReportsMetadataThenDatabaseStages()
    {
        // Arrange
        var album = new AlbumEntity("Album", "Artist", 2000);
        var snap = Snapshot("Artist/Album/01.flac", "T", "1", new TrackSidecar
        {
            DiscNumber = 1
        });

        // Act
        await CreateCoordinator().ExecuteAsync(_reporter, Request([snap], album: album));

        // Assert — no MovingFiles / RemovingOldFolder stages when nothing moved.
        Assert.Equal(
            [
                "begin:WritingMetadata", "complete:WritingMetadata",
                "begin:UpdatingDatabase", "complete:UpdatingDatabase"
            ],
            _events);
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
            "No Good (Start the Dance)", "2", new TrackSidecar
            {
                DiscNumber = 1
            });

        // Act
        await CreateCoordinator().ExecuteAsync(_reporter, Request([snap], album: album));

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
        var snap = Snapshot("Artist/Album/01.flac", "T", "1", new TrackSidecar
        {
            DiscNumber = 1
        });

        // Act
        await CreateCoordinator().ExecuteAsync(
            _reporter, Request([snap], "Definitely Maybe", album: album));

        // Assert — found under the new name; the distinctive old word no longer matches.
        Assert.Contains(album.Id, _search.SearchAlbums("Definitely Maybe"));
        Assert.DoesNotContain(album.Id, _search.SearchAlbums("Bootleg"));
    }

    // ── Folder move ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task Execute_WithFolderMove_ReportsNewPaths_AndQueuesOldFolderDeletion()
    {
        // Arrange — the album has one track; the folder sync reports a successful move with a new path.
        var album = new AlbumEntity("Album", "Artist", 2000);
        var track = new TrackEntity("Artist/Album/01.flac")
        {
            Name = "T",
            Index = 1,
            MediaPoolId = _pool.Id
        };
        album.Tracks.Add(track);
        var snap = new TrackSaveSnapshot(track.Id, _pool.Id, "Artist/Album/01.flac", 1, "T", "1",
            new TrackSidecar
            {
                DiscNumber = 1
            });
        var newRelative = new Dictionary<TrackId, string>
        {
            [track.Id] = "New Artist/New Album/01.flac"
        };
        _folderSync.SyncFolderAsync(album, "New Artist", "Album",
                Arg.Any<IProgress<(int, string)>>(), CancellationToken.None)
            .Returns(new AlbumFolderSyncResult(true, Path.Combine(_root, "New Artist/New Album"),
                newRelative, Path.Combine(_root, "Artist/Album")));

        // Act
        var result = await CreateCoordinator().ExecuteAsync(
            _reporter, Request([snap], artist: "New Artist", hasFolderMove: true, album: album));

        // Assert — the move's new paths are reported back (the caller applies them to the in-memory
        // model; the coordinator deliberately leaves the passed-in album untouched)...
        Assert.Equal("New Artist/New Album/01.flac", result.NewTrackPaths![track.Id]);
        Assert.Equal(Path.Combine("New Artist", "New Album"), result.NewDirectoryPath);
        Assert.Equal("Artist/Album/01.flac", track.FilePath); // unchanged: coordinator does not mutate
        // ...the moved paths reached the DB through the single consolidated save (one transaction, not a
        // separate file-path commit)...
        await _trackId.Received(1).SaveAlbumEditAsync(
            album.Id, "Album", "New Artist", 2000u, Arg.Any<IReadOnlyList<string>>(),
            Arg.Any<IReadOnlyList<TrackDetailUpdate>>(),
            Arg.Is<IReadOnlyDictionary<TrackId, string>?>(paths =>
                paths != null && paths[track.Id] == "New Artist/New Album/01.flac"),
            album.Version, Arg.Any<string?>(), CancellationToken.None);
        // ...and the old folder was queued for deletion (a real, queued side effect of the move).
        await _folderSync.Received(1).QueueFolderDeletionAsync(Path.Combine(_root, "Artist/Album"), _root);
        Assert.Contains("begin:MovingFiles", _events);
        Assert.Contains("begin:RemovingOldFolder", _events);
    }

    [Fact]
    public async Task Execute_WithoutFolderMove_ReportsNoNewPaths()
    {
        // A save with no move reports no path changes, so the caller applies nothing to the model.
        var album = new AlbumEntity("Album", "Artist", 2000);
        var snap = Snapshot("Artist/Album/01.flac", "T", "1", new TrackSidecar
        {
            DiscNumber = 1
        });

        var result = await CreateCoordinator().ExecuteAsync(_reporter, Request([snap], album: album));

        Assert.Null(result.NewTrackPaths);
        Assert.Null(result.NewDirectoryPath);
    }

    [Fact]
    public async Task Execute_FolderMoveFails_FailsStage_AndDoesNotUpdateDatabase()
    {
        // Arrange — the sync returns an error, which must abort the save before the DB stage.
        var album = new AlbumEntity("Album", "Artist", 2000);
        var snap = Snapshot("Artist/Album/01.flac", "T", "1", new TrackSidecar
        {
            DiscNumber = 1
        });
        _folderSync.SyncFolderAsync(album, "Artist", "Album",
                Arg.Any<IProgress<(int, string)>>(), CancellationToken.None)
            .Returns(new AlbumFolderSyncResult(false, null, null, Error: "disk full"));

        // Act
        await CreateCoordinator().ExecuteAsync(
            _reporter, Request([snap], hasFolderMove: true, album: album));

        // Assert — the move stage failed and the save aborted (no database stage was entered).
        Assert.Contains("fail:MovingFiles:disk full", _events);
        Assert.DoesNotContain("begin:UpdatingDatabase", _events);
    }
}