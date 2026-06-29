using System.Collections.ObjectModel;
using Album.Plugin.MediaScan;
using Album.Plugin.Metadata;
using Album.Plugin.Tracks;
using Aurena.Core.TypedIds;
using AlbumEntity = Album.Plugin.Data.Models.Album;
using AlbumSidecar = Album.Plugin.Data.Models.AlbumSidecar;
using TrackEntity = Album.Plugin.Data.Models.AlbumTrack;
using TrackSidecar = Album.Plugin.Data.Models.TrackSidecar;

namespace Album.Plugin.Tests;

// AlbumEditOperations holds the UI-free transforms behind the metadata editor's save and fingerprint
// workflows. These assert the parsing/mapping/fall-back rules directly, which is the regression net for
// the refactor that decomposes RunFingerprintAsync and SaveSidecarsAsync.
public class AlbumEditOperationsTests
{
    // ── BuildSnapshots ───────────────────────────────────────────────────────────

    [Fact]
    public void BuildSnapshots_CarriesEditedFields()
    {
        // Arrange
        var vm = Track("song", 3, 2);
        vm.EditName = "Renamed";
        vm.EditIndex = "5";
        vm.EditDiscNumber = "2";

        // Act
        var snapshot = AlbumEditOperations.BuildSnapshots([vm]).Single();

        // Assert
        Assert.Equal("Renamed", snapshot.EditName);
        Assert.Equal("5", snapshot.EditIndex);
        Assert.Equal(2, snapshot.DiscNumber);
    }

    [Fact]
    public void BuildSnapshots_NonNumericDiscNumber_FallsBackToTrackDiscNumber()
    {
        // Arrange
        var vm = Track("song", disc: 4);
        vm.EditDiscNumber = string.Empty; // non-numeric, so the snapshot keeps the model's disc

        // Act
        var snapshot = AlbumEditOperations.BuildSnapshots([vm]).Single();

        // Assert
        Assert.Equal(4, snapshot.DiscNumber);
    }

    [Fact]
    public void BuildSnapshots_PrefersProposedSidecarOverOriginal()
    {
        // Arrange
        var vm = Track("song");
        vm.OriginalSidecar = new TrackSidecar
        {
            Title = "original"
        };
        vm.ProposedSidecar = new TrackSidecar
        {
            Title = "proposed"
        };

        // Act
        var snapshot = AlbumEditOperations.BuildSnapshots([vm]).Single();

        // Assert
        Assert.Equal("proposed", snapshot.Sidecar!.Title);
    }

    // ── ApplyToInMemoryModel ─────────────────────────────────────────────────────

    [Fact]
    public void ApplyToInMemoryModel_UpdatesCollectionHeaderAndTrackFields()
    {
        // Arrange
        var collection = new AlbumEntity("Old", "Old Artist", 1990);
        var vm = Track("song");
        vm.EditName = "New Title";
        vm.EditIndex = "7";
        vm.EditDiscNumber = "2";

        // Act
        AlbumEditOperations.ApplyToInMemoryModel(collection, [vm], "New Album", "New Artist", 2020);

        // Assert
        Assert.Equal("New Album", collection.Name);
        Assert.Equal("New Artist", collection.Artist);
        Assert.Equal(2020u, collection.Year);
        Assert.Equal("New Title", vm.Track.Name);
        Assert.Equal(7, vm.Track.Index);
        Assert.Equal(2, vm.Track.DiscNumber);
    }

    [Fact]
    public void ApplyToInMemoryModel_NonNumericIndex_LeavesTrackIndexUnchanged()
    {
        // Arrange
        var collection = new AlbumEntity("Album", "Artist", 2000);
        var vm = Track("song", 9);
        vm.EditIndex = string.Empty;

        // Act
        AlbumEditOperations.ApplyToInMemoryModel(collection, [vm], "Album", "Artist", 2000);

        // Assert
        Assert.Equal(9, vm.Track.Index);
    }

    [Fact]
    public void ApplyToInMemoryModel_StampsRecordingIdFromSidecar()
    {
        // Arrange
        var collection = new AlbumEntity("Album", "Artist", 2000);
        var vm = Track("song");
        vm.ProposedSidecar = new TrackSidecar
        {
            Title = "song",
            MbRecordingId = "rec-123"
        };

        // Act
        AlbumEditOperations.ApplyToInMemoryModel(collection, [vm], "Album", "Artist", 2000);

        // Assert
        Assert.Equal("rec-123", vm.Track.MbRecordingId);
        Assert.True(vm.IsFingerprinted);
    }

    // ── ApplyMovedPaths ──────────────────────────────────────────────────────────

    [Fact]
    public void ApplyMovedPaths_RepointsTracksAndDirectory()
    {
        // Arrange — an album whose folder moved; each track has a new pool-relative path.
        var album = new AlbumEntity("Album", "Artist", 2000)
        {
            DirectoryPath = "Old Artist/Album"
        };
        var t1 = new TrackEntity("Old Artist/Album/01.flac")
        {
            Index = 1
        };
        var t2 = new TrackEntity("Old Artist/Album/02.flac")
        {
            Index = 2
        };
        album.Tracks.AddRange([t1, t2]);
        var newPaths = new Dictionary<TrackId, string>
        {
            [t1.Id] = "New Artist/Album/01.flac",
            [t2.Id] = "New Artist/Album/02.flac"
        };

        // Act
        AlbumEditOperations.ApplyMovedPaths(album, newPaths, "New Artist/Album");

        // Assert
        Assert.Equal("New Artist/Album/01.flac", t1.FilePath);
        Assert.Equal("New Artist/Album/02.flac", t2.FilePath);
        Assert.Equal("New Artist/Album", album.DirectoryPath);
    }

    [Fact]
    public void ApplyMovedPaths_LeavesUnlistedTracksAndNullDirectoryUntouched()
    {
        // Arrange — only one track moved, and no new directory is supplied.
        var album = new AlbumEntity("Album", "Artist", 2000)
        {
            DirectoryPath = "Artist/Album"
        };
        var moved = new TrackEntity("Artist/Album/01.flac")
        {
            Index = 1
        };
        var kept = new TrackEntity("Artist/Album/02.flac")
        {
            Index = 2
        };
        album.Tracks.AddRange([moved, kept]);

        // Act
        AlbumEditOperations.ApplyMovedPaths(
            album, new Dictionary<TrackId, string>
            {
                [moved.Id] = "Artist/Renamed/01.flac"
            }, null);

        // Assert — only the listed track moved; the directory is unchanged when none is given.
        Assert.Equal("Artist/Renamed/01.flac", moved.FilePath);
        Assert.Equal("Artist/Album/02.flac", kept.FilePath);
        Assert.Equal("Artist/Album", album.DirectoryPath);
    }

    // ── BuildScanInputs ──────────────────────────────────────────────────────────

    [Fact]
    public void BuildScanInputs_KeepsOnlyMatchedTracks_InOrder()
    {
        // Arrange
        var matched = Track("a", disc: 1);
        matched.EditIndex = "1";
        var unmatched = Track("b", disc: 1);
        var trackPaths = new List<(TrackViewModel Vm, string AbsPath)>
        {
            (matched, "/pool/a.flac"),
            (unmatched, "/pool/b.flac")
        };
        var results = new Dictionary<string, FileScanResult>
        {
            ["/pool/a.flac"] = ScanResult("/pool/a.flac", Recording("rec-a")),
            ["/pool/b.flac"] = ScanResult("/pool/b.flac", null)
        };

        // Act
        var inputs = AlbumEditOperations.BuildScanInputs(trackPaths, results);

        // Assert
        var input = Assert.Single(inputs);
        Assert.Equal("/pool/a.flac", input.Key);
        Assert.Equal("rec-a", input.Recording.MbRecordingId);
        Assert.Equal("1", input.EditIndex);
    }

    [Fact]
    public void BuildScanInputs_SkipsTracksWithNoResult()
    {
        // Arrange
        var vm = Track("a");
        var trackPaths = new List<(TrackViewModel Vm, string AbsPath)>
        {
            (vm, "/pool/a.flac")
        };
        var results = new Dictionary<string, FileScanResult>();

        // Act
        var inputs = AlbumEditOperations.BuildScanInputs(trackPaths, results);

        // Assert
        Assert.Empty(inputs);
    }

    // ── ApplyFingerprintOutcome ──────────────────────────────────────────────────

    [Fact]
    public void ApplyFingerprintOutcome_WithRelease_UpdatesSessionAndMatchedTracks()
    {
        // Arrange
        var (session, vm) = ActiveSession("/pool/a.flac");
        var outcome = new FingerprintOutcome(
            "Resolved Album",
            "Resolved Artist",
            "1999",
            new AlbumSidecar
            {
                ReleaseName = "Resolved Album"
            },
            [
                new FingerprintTrackOutcome(
                    "/pool/a.flac", null, "Resolved Title",
                    new TrackSidecar
                    {
                        Title = "Resolved Title"
                    })
            ]);

        // Act
        AlbumEditOperations.ApplyFingerprintOutcome(
            outcome, session, new Dictionary<string, TrackViewModel>
            {
                ["/pool/a.flac"] = vm
            });

        // Assert
        Assert.Equal("Resolved Album", session.EditCollectionName);
        Assert.Equal("Resolved Artist", session.EditCollectionArtist);
        Assert.Equal("1999", session.EditCollectionYear);
        Assert.NotNull(session.ProposedAlbumSidecar);
        Assert.Equal("Resolved Title", vm.EditName);
        Assert.Equal("Resolved Title", vm.ProposedSidecar!.Title);
    }

    [Fact]
    public void ApplyFingerprintOutcome_NoRelease_LeavesAlbumMetadataUntouched()
    {
        // Arrange
        var (session, vm) = ActiveSession("/pool/a.flac");
        var originalName = session.EditCollectionName;
        var outcome = new FingerprintOutcome(
            null, null, null, null,
            [
                new FingerprintTrackOutcome(
                    "/pool/a.flac", null, "Track Only",
                    new TrackSidecar
                    {
                        Title = "Track Only"
                    })
            ]);

        // Act
        AlbumEditOperations.ApplyFingerprintOutcome(
            outcome, session, new Dictionary<string, TrackViewModel>
            {
                ["/pool/a.flac"] = vm
            });

        // Assert — album fields unchanged, but the per-track result still applied
        Assert.Equal(originalName, session.EditCollectionName);
        Assert.Null(session.ProposedAlbumSidecar);
        Assert.Equal("Track Only", vm.EditName);
    }

    [Fact]
    public void ApplyFingerprintOutcome_UnknownKey_IsSkipped()
    {
        // Arrange
        var (session, vm) = ActiveSession("/pool/a.flac");
        var outcome = new FingerprintOutcome(
            null, null, null, null,
            [
                new FingerprintTrackOutcome(
                    "/pool/missing.flac", null, "Ghost", new TrackSidecar
                    {
                        Title = "Ghost"
                    })
            ]);

        // Act
        AlbumEditOperations.ApplyFingerprintOutcome(
            outcome, session, new Dictionary<string, TrackViewModel>
            {
                ["/pool/a.flac"] = vm
            });

        // Assert — the present track is untouched, the missing one silently ignored
        Assert.Equal("song", vm.EditName);
        Assert.Null(vm.ProposedSidecar);
    }

    // ── helpers ──────────────────────────────────────────────────────────────────

    private static TrackViewModel Track(string name, int index = 1, int disc = 1, string path = "/pool/song.flac")
        => new(new TrackEntity(path)
        {
            Name = name,
            Index = index,
            DiscNumber = disc
        });

    private static MusicBrainzRecording Recording(string id)
        => new(id, "Title", "Artist", "Album", 2000, 1, 0.9, [
        ], [
        ]);

    private static FileScanResult ScanResult(string path, MusicBrainzRecording? recording)
        => new(
            path, "tag title", "tag artist", recording,
            recording is null ? FileScanStatus.NoMatch : FileScanStatus.Matched);

    private static (TrackEditSession Session, TrackViewModel Vm) ActiveSession(string path)
    {
        var vm = new TrackViewModel(new TrackEntity(path)
        {
            Name = "song",
            Index = 1,
            DiscNumber = 1
        });
        var tracks = new ObservableCollection<TrackViewModel>
        {
            vm
        };
        var session = new TrackEditSession(tracks);
        session.EditCollectionName = "Album";
        session.EditCollectionArtist = "Artist";
        session.EditCollectionYear = "2000";
        session.CaptureOriginals("Album", "Artist", "2000");
        session.IsActive = true;
        session.SubscribeAll();
        return (session, vm);
    }
}