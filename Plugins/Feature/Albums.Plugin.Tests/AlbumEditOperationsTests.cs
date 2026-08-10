// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.ObjectModel;
using Albums.Plugin.Data.Models;
using Albums.Plugin.MediaScan;
using Albums.Plugin.Metadata;
using Albums.Plugin.Tracks;
using Aurena.Core.TypedIds;
using AlbumEntity = Albums.Plugin.Data.Models.Album;
using AlbumSidecar = Albums.Plugin.Data.Models.AlbumSidecar;
using TrackEntity = Albums.Plugin.Data.Models.AlbumTrack;
using TrackSidecar = Albums.Plugin.Data.Models.TrackSidecar;

namespace Albums.Plugin.Tests;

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

    // ── MirrorRelocation ─────────────────────────────────────────────────────────

    [Fact]
    public void MirrorRelocation_MovesFolderAndTrackPaths_InPlace()
    {
        // Arrange — a live album at its old folder, and a snapshot of the same album after a relocation
        // moved its folder and every track file to a new folder.
        var live = new AlbumEntity("Album", "Artist", 2000)
        {
            DirectoryPath = "Old Artist/Old Album",
            Tracks =
            {
                new TrackEntity("Old Artist/Old Album/1.flac"),
                new TrackEntity("Old Artist/Old Album/2.flac")
            }
        };
        var snapshot = RelocatedSnapshot(
            live, "New Artist/New Album",
            [
                (live.Tracks[0].Id, "New Artist/New Album/1.flac"),
                (live.Tracks[1].Id, "New Artist/New Album/2.flac")
            ]);

        var trackInstances = live.Tracks.ToList();

        // Act
        AlbumEditOperations.MirrorRelocation(live, snapshot);

        // Assert — the folder and each track path now point at the new location …
        Assert.Equal("New Artist/New Album", live.DirectoryPath);
        Assert.Equal("New Artist/New Album/1.flac", live.Tracks[0].FilePath);
        Assert.Equal("New Artist/New Album/2.flac", live.Tracks[1].FilePath);

        // … updated on the same instances, so the open view's track view models and playback keep working.
        Assert.Same(trackInstances[0], live.Tracks[0]);
        Assert.Same(trackInstances[1], live.Tracks[1]);
    }

    [Fact]
    public void MirrorRelocation_MetadataOnlyUpdate_LeavesPathsUnchanged()
    {
        // Arrange — a snapshot carrying identical paths (a rename that didn't move the folder, or a
        // genre-only rescan): the mirror must not disturb the live paths.
        var live = new AlbumEntity("Album", "Artist", 2000)
        {
            DirectoryPath = "Artist/Album",
            Tracks =
            {
                new TrackEntity("Artist/Album/1.flac")
            }
        };
        var snapshot = RelocatedSnapshot(
            live, "Artist/Album", [(live.Tracks[0].Id, "Artist/Album/1.flac")]);

        // Act
        AlbumEditOperations.MirrorRelocation(live, snapshot);

        // Assert
        Assert.Equal("Artist/Album", live.DirectoryPath);
        Assert.Equal("Artist/Album/1.flac", live.Tracks[0].FilePath);
    }

    [Fact]
    public void MirrorRelocation_SnapshotTrackNotInLiveAlbum_IsIgnored()
    {
        // Arrange — a snapshot track whose id the live album doesn't carry is skipped rather than added
        // (the live graph owns membership).
        var live = new AlbumEntity("Album", "Artist", 2000)
        {
            DirectoryPath = "Old",
            Tracks =
            {
                new TrackEntity("Old/1.flac")
            }
        };
        var snapshot = RelocatedSnapshot(
            live, "New",
            [(live.Tracks[0].Id, "New/1.flac"), (TrackId.Generate(), "New/ghost.flac")]);

        // Act
        AlbumEditOperations.MirrorRelocation(live, snapshot);

        // Assert
        Assert.Single(live.Tracks);
        Assert.Equal("New/1.flac", live.Tracks[0].FilePath);
    }

    // ── AdoptRelocation ──────────────────────────────────────────────────────────

    [Fact]
    public void AdoptRelocation_AfterMove_DoesNotLeaveSessionFalselyDirty()
    {
        // Arrange — an album being edited, its baseline captured at the current (old) paths and clean.
        var live = new AlbumEntity("Album", "Artist", 2000)
        {
            DirectoryPath = "Old Artist/Old Album",
            Tracks =
            {
                Numbered("Old Artist/Old Album/1.flac")
            }
        };
        var (session, _) = ActiveSessionOver(live);
        Assert.False(session.HasUnsavedChanges);

        var snapshot = RelocatedSnapshot(
            live, "New Artist/New Album", [(live.Tracks[0].Id, "New Artist/New Album/1.flac")]);

        // Act — the background relocation's committed paths arrive.
        var changed = AlbumEditOperations.AdoptRelocation(live, snapshot, session);

        // Assert — the paths moved on the live model, but the session is NOT reported as unsaved: the
        // move re-baselined it rather than reading as a fresh edit.
        Assert.True(changed);
        Assert.Equal("New Artist/New Album/1.flac", live.Tracks[0].FilePath);
        Assert.False(session.HasUnsavedChanges);
    }

    [Fact]
    public void AdoptRelocation_PreservesGenuinePendingEdit()
    {
        // Arrange — the user has typed a new album name after saving (a genuine pending edit) while the
        // relocation is still running.
        var live = new AlbumEntity("Album", "Artist", 2000)
        {
            DirectoryPath = "Old",
            Tracks =
            {
                Numbered("Old/1.flac")
            }
        };
        var (session, _) = ActiveSessionOver(live);
        session.EditCollectionName = "Renamed Again";
        Assert.True(session.HasUnsavedChanges);

        var snapshot = RelocatedSnapshot(live, "New", [(live.Tracks[0].Id, "New/1.flac")]);

        // Act
        AlbumEditOperations.AdoptRelocation(live, snapshot, session);

        // Assert — adopting the move must not swallow the user's pending rename.
        Assert.True(session.HasUnsavedChanges);
    }

    [Fact]
    public void AdoptRelocation_MetadataOnlyUpdate_LeavesSessionUntouched()
    {
        // Arrange — a snapshot with identical paths (no move): nothing to adopt.
        var live = new AlbumEntity("Album", "Artist", 2000)
        {
            DirectoryPath = "Artist/Album",
            Tracks =
            {
                Numbered("Artist/Album/1.flac")
            }
        };
        var (session, _) = ActiveSessionOver(live);
        var snapshot = RelocatedSnapshot(
            live, "Artist/Album", [(live.Tracks[0].Id, "Artist/Album/1.flac")]);

        // Act
        var changed = AlbumEditOperations.AdoptRelocation(live, snapshot, session);

        // Assert
        Assert.False(changed);
        Assert.False(session.HasUnsavedChanges);
    }

    // A 1-based track entity (real tracks number from 1; the edit fields clamp to >= 1, so a 0 default
    // would read as a spurious edit against the raw baseline).
    private static TrackEntity Numbered(string path) => new(path)
    {
        Index = 1,
        DiscNumber = 1
    };

    // A clean, active edit session over the album's own track instances, baseline captured at the album's
    // current values — the state the editor is in immediately after a save commits.
    private static (TrackEditSession Session, ObservableCollection<TrackViewModel> Tracks) ActiveSessionOver(
        AlbumEntity album)
    {
        var tracks = new ObservableCollection<TrackViewModel>(
            album.Tracks.Select(t => new TrackViewModel(t)));
        var session = new TrackEditSession(tracks);
        session.IsActive = true;
        session.EditCollectionName = album.Name;
        session.EditCollectionArtist = album.Artist;
        session.EditCollectionYear = album.Year.ToString();
        session.CaptureOriginals(album.Name, album.Artist, album.Year.ToString());
        session.SubscribeAll();
        return (session, tracks);
    }

    // Freezes a snapshot of album as it would look after a relocation: a fresh album carrying the same
    // track ids at their new folder/paths, then AlbumSnapshot.From (the same seam the pointer-flip uses).
    private static AlbumSnapshot RelocatedSnapshot(
        AlbumEntity album, string newDirectory, IReadOnlyList<(TrackId Id, string Path)> newTrackPaths)
    {
        var relocated = new AlbumEntity(album.Id, album.Name)
        {
            DirectoryPath = newDirectory
        };
        foreach (var (id, path) in newTrackPaths)
        {
            relocated.Tracks.Add(new TrackEntity(path)
            {
                Id = id
            });
        }

        return AlbumSnapshot.From(relocated);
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