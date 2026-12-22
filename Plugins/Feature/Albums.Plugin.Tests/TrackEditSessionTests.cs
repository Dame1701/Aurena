// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;
using System.Collections.ObjectModel;
using System.ComponentModel;
using Albums.Plugin.Data.Models;
using Albums.Plugin.Tracks;
using Aurena.Core.TypedIds;
using AlbumEntity = Albums.Plugin.Data.Models.Album;
using TrackEntity = Albums.Plugin.Data.Models.AlbumTrack;

namespace Albums.Plugin.Tests;

public class TrackEditSessionTests
{
    [Fact]
    public void HasUnsavedChanges_FalseWhenNotActive()
    {
        // Arrange
        var session = ActiveSession(Track("a"));
        session.IsActive = false;

        // Act
        session.EditCollectionName = "Changed";

        // Assert
        Assert.False(session.HasUnsavedChanges);
    }

    [Fact]
    public void HasUnsavedChanges_FalseWhenMatchingSnapshot()
    {
        // Arrange
        var session = ActiveSession(Track("a"));

        // Assert
        Assert.False(session.HasUnsavedChanges);
    }

    [Fact]
    public void HasUnsavedChanges_TrueWhenHeaderFieldChanged()
    {
        // Arrange
        var session = ActiveSession(Track("a"));

        // Act
        session.EditCollectionName = "Different";

        // Assert
        Assert.True(session.HasUnsavedChanges);
    }

    [Fact]
    public void HasUnsavedChanges_TrueWhenTrackCountDiffersFromSnapshot()
    {
        // Arrange
        var (session, tracks) = NewSession(Track("a"));
        session.Begin(string.Empty, string.Empty, string.Empty);

        // Act
        tracks.Add(Track("b"));

        // Assert
        Assert.True(session.HasUnsavedChanges);
    }

    [Fact]
    public void HasUnsavedChanges_TrueWhenTrackEditNameChanged()
    {
        // Arrange
        var track = Track("a");
        var session = ActiveSession(track);

        // Act
        track.Edit.Name = "renamed";

        // Assert
        Assert.True(session.HasUnsavedChanges);
    }

    [Fact]
    public void HasUnsavedChanges_TrueWhenFolderSyncPending()
    {
        // Arrange
        var session = ActiveSession(Track("a"));

        // Act
        session.RequestFolderSync();

        // Assert
        Assert.True(session.HasUnsavedChanges);
    }

    [Fact]
    public void HasUnsavedChanges_TrueWhenProposedAlbumSidecarSet()
    {
        // Arrange
        var session = ActiveSession(Track("a"));

        // Act
        session.ProposedAlbumSidecar = new AlbumSidecar
        {
            ReleaseName = "X"
        };

        // Assert
        Assert.True(session.HasUnsavedChanges);
    }

    [Fact]
    public void HasAlbumSidecarChanges_FalseWhenNoProposedSidecar()
    {
        // Arrange
        var session = ActiveSession(Track("a"));

        // Assert
        Assert.False(session.HasAlbumSidecarChanges);
    }

    [Fact]
    public void HasAlbumSidecarChanges_TrueWhenProposedAndNoOriginal()
    {
        // Arrange
        var session = ActiveSession(Track("a"));

        // Act
        session.ProposedAlbumSidecar = new AlbumSidecar
        {
            ReleaseName = "X"
        };

        // Assert
        Assert.True(session.HasAlbumSidecarChanges);
    }

    [Fact]
    public void HasAlbumSidecarChanges_FalseWhenProposedEqualsOriginal()
    {
        // Arrange
        var session = ActiveSession(Track("a"));
        var original = new AlbumSidecar
        {
            ReleaseName = "X",
            Genres = ["rock"]
        };
        session.OriginalAlbumSidecar = original;

        // Act
        session.ProposedAlbumSidecar = original.Clone();

        // Assert
        Assert.False(session.HasAlbumSidecarChanges);
    }

    [Fact]
    public void HasAlbumSidecarChanges_TrueWhenProposedDiffersFromOriginal()
    {
        // Arrange
        var session = ActiveSession(Track("a"));
        session.OriginalAlbumSidecar = new AlbumSidecar
        {
            ReleaseName = "X"
        };

        // Act
        session.ProposedAlbumSidecar = new AlbumSidecar
        {
            ReleaseName = "Y"
        };

        // Assert
        Assert.True(session.HasAlbumSidecarChanges);
    }

    [Fact]
    public void HasPendingSidecarChanges_TrueWhenTrackHasSidecarChanges()
    {
        // Arrange
        var track = Track("a");
        var session = ActiveSession(track);
        track.OriginalSidecar = new TrackSidecar
        {
            Title = "a"
        };
        track.ProposedSidecar = new TrackSidecar
        {
            Title = "b"
        };

        // Assert
        Assert.True(session.HasPendingSidecarChanges);
    }

    [Fact]
    public void EditCollectionNameSetter_RaisesHasUnsavedChanges()
    {
        // Arrange
        var session = ActiveSession(Track("a"));
        var raised = false;
        ((INotifyPropertyChanged)session).PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(TrackEditSession.HasUnsavedChanges))
            {
                raised = true;
            }
        };

        // Act
        session.EditCollectionName = "New";

        // Assert
        Assert.True(raised);
    }

    [Fact]
    public void EditNameChange_UpdatesProposedSidecarTitle()
    {
        // Arrange
        var track = Track("a");
        ActiveSession(track);
        track.OriginalSidecar = new TrackSidecar
        {
            Title = "a",
            TrackNumber = 1
        };

        // Act
        track.Edit.Name = "renamed";

        // Assert
        Assert.NotNull(track.ProposedSidecar);
        Assert.Equal("renamed", track.ProposedSidecar.Title);
    }

    [Fact]
    public void EditCollectionNameSetter_SyncsToProposedAlbumSidecar()
    {
        // Arrange
        var session = ActiveSession(Track("a"));
        session.OriginalAlbumSidecar = new AlbumSidecar
        {
            ReleaseName = "Album",
            ArtistName = "Artist"
        };
        session.ProposedAlbumSidecar = session.OriginalAlbumSidecar.Clone();

        // Act
        session.EditCollectionName = "Renamed Album";

        // Assert
        Assert.Equal("Renamed Album", session.ProposedAlbumSidecar!.ReleaseName);
    }

    [Fact]
    public void End_StopsTrackEditsFromAffectingDirtyState()
    {
        // Arrange
        var track = Track("a");
        var session = ActiveSession(track);
        session.End();

        // Act
        track.Edit.Name = "renamed";

        // Assert — the snapshot still reflects the original name, so the comparison is dirty,
        // but no ProposedSidecar was produced because the subscription was torn down.
        Assert.Null(track.ProposedSidecar);
    }

    [Fact]
    public void CanSave_FalseWhenNoUnsavedChanges()
    {
        // Arrange
        var session = ActiveSession(Track("a"));

        // Assert — active but clean
        Assert.False(session.CanSave);
    }

    [Fact]
    public void CanSave_TrueWhenDirtyAndUnlocked()
    {
        // Arrange
        var session = ActiveSession(Track("a"));

        // Act
        session.EditCollectionName = "Changed";

        // Assert
        Assert.True(session.CanSave);
    }

    [Fact]
    public void CanSave_FalseWhenDirtyButLocked()
    {
        // Arrange
        var session = ActiveSession(Track("a"));
        session.EditCollectionName = "Changed";

        // Act — a scan locks editing
        session.IsLocked = true;

        // Assert
        Assert.False(session.CanSave);
    }

    [Fact]
    public void CanSave_TrueAgainAfterLockReleased()
    {
        // Arrange
        var session = ActiveSession(Track("a"));
        session.EditCollectionName = "Changed";
        session.IsLocked = true;

        // Act
        session.IsLocked = false;

        // Assert
        Assert.True(session.CanSave);
    }

    [Fact]
    public void IsLockedSetter_RaisesCanSave()
    {
        // Arrange
        var session = ActiveSession(Track("a"));
        var raised = false;
        ((INotifyPropertyChanged)session).PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(TrackEditSession.CanSave))
            {
                raised = true;
            }
        };

        // Act
        session.IsLocked = true;

        // Assert
        Assert.True(raised);
    }

    [Fact]
    public void HeaderEdit_RaisesCanSave()
    {
        // Arrange
        var session = ActiveSession(Track("a"));
        var raised = false;
        ((INotifyPropertyChanged)session).PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(TrackEditSession.CanSave))
            {
                raised = true;
            }
        };

        // Act
        session.EditCollectionName = "Changed";

        // Assert
        Assert.True(raised);
    }

    [Fact]
    public void RaiseDirtyChanged_RaisesHasUnsavedChanges()
    {
        // Arrange
        var session = ActiveSession(Track("a"));
        var raised = false;
        ((INotifyPropertyChanged)session).PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(TrackEditSession.HasUnsavedChanges))
            {
                raised = true;
            }
        };

        // Act
        session.RaiseDirtyChanged();

        // Assert
        Assert.True(raised);
    }

    // Mirrors the in-memory portion of TrackListViewModel.SaveSidecarsAsync when track
    // view-models are REUSED rather than recreated: mutate the model to the edited values,
    // tear down subscriptions, reset edit fields, recapture the baseline, then re-subscribe
    // to the same instances.
    private static (TrackEditSession Session, ObservableCollection<TrackViewModel> Tracks) ActiveSessionWith(
        params TrackViewModel[] tracks)
    {
        var (session, collection) = NewSession(tracks);
        session.Begin("Album", "Artist", "2000");
        return (session, collection);
    }

    private static void SimulateSaveCycle(
        TrackEditSession session,
        IReadOnlyList<TrackViewModel> tracks,
        string name,
        string artist,
        string year)
    {
        foreach (var vm in tracks)
        {
            vm.Track.Name = vm.Edit.Name;
            if (int.TryParse(vm.Edit.Index, out var idx))
            {
                vm.Track.Index = idx;
            }

            if (int.TryParse(vm.Edit.DiscNumber, out var disc) && disc >= 1)
            {
                vm.Track.DiscNumber = disc;
            }
        }

        session.Rebaseline(name, artist, year, null);
    }

    [Fact]
    public void SaveCycle_ReusedInstances_ResultsInCleanBaseline()
    {
        // Arrange
        var track = Track("a");
        var (session, tracks) = ActiveSessionWith(track);
        track.Edit.Name = "renamed";

        // Act
        SimulateSaveCycle(session, tracks, "Album", "Artist", "2000");

        // Assert
        Assert.False(session.HasUnsavedChanges);
    }

    [Fact]
    public void SaveCycle_ReusedInstances_ReEditMarksDirtyAgain()
    {
        // Arrange
        var track = Track("a");
        var (session, tracks) = ActiveSessionWith(track);
        track.Edit.Name = "renamed";
        SimulateSaveCycle(session, tracks, "Album", "Artist", "2000");

        // Act
        track.Edit.Name = "renamed again";

        // Assert
        Assert.True(session.HasUnsavedChanges);
    }

    [Fact]
    public void SaveCycle_ReusedInstances_DoesNotLeaveDoubleSubscription()
    {
        // Arrange
        var track = Track("a");
        var (session, tracks) = ActiveSessionWith(track);
        SimulateSaveCycle(session, tracks, "Album", "Artist", "2000");

        var dirtyRaises = 0;
        ((INotifyPropertyChanged)session).PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(TrackEditSession.HasUnsavedChanges))
            {
                dirtyRaises++;
            }
        };

        // Act
        track.Edit.Name = "edited once";

        // Assert
        Assert.Equal(1, dirtyRaises);
    }

    [Fact]
    public void SaveCycle_ReusedInstances_ProposedSidecarFlowsThroughNewSubscription()
    {
        // Arrange
        var track = Track("a");
        var (session, tracks) = ActiveSessionWith(track);
        track.OriginalSidecar = new TrackSidecar
        {
            Title = "a",
            TrackNumber = 1
        };
        SimulateSaveCycle(session, tracks, "Album", "Artist", "2000");

        // Act
        track.Edit.Name = "renamed";

        // Assert
        Assert.NotNull(track.ProposedSidecar);
        Assert.Equal("renamed", track.ProposedSidecar.Title);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(150, 120)]
    public void HasUnsavedChanges_FalseOnEntry_ForTrackWhoseNumbersFallOutsideTheEditRange(int index, int disc)
    {
        // Arrange — an unindexed track (0) or an oversized one shows its number clamped to 1..99 in the
        // edit fields; the baseline must be taken from those same fields or the editor opens dirty.
        var track = Track("a", index, disc);

        // Act
        var session = ActiveSession(track);

        // Assert
        Assert.False(session.HasUnsavedChanges);
    }

    [Fact]
    public void Discard_PutsADiscardedReorderBack()
    {
        // Arrange — the rows are reordered live as they are dragged, so leaving edit mode without
        // saving has to undo it; otherwise the list keeps an order the album never got.
        var a = Track("a", path: "/pool/a.flac");
        var b = Track("b", path: "/pool/b.flac");
        var c = Track("c", path: "/pool/c.flac");
        var (session, tracks) = NewSession(a, b, c);
        session.Begin(string.Empty, string.Empty, string.Empty);
        tracks.Move(2, 0);

        // Act
        session.Discard();

        // Assert
        Assert.Equal([a, b, c], tracks);
        Assert.False(session.HasUnsavedChanges);
    }

    [Fact]
    public void Discard_KeepsRowsTheBaselineNeverSaw()
    {
        // Arrange — a rescan can add a row mid-edit, and it has no captured position to go back to.
        var a = Track("a", path: "/pool/a.flac");
        var b = Track("b", path: "/pool/b.flac");
        var (session, tracks) = NewSession(a, b);
        session.Begin(string.Empty, string.Empty, string.Empty);
        var added = Track("c", path: "/pool/c.flac");
        tracks.Insert(0, added);

        // Act
        session.Discard();

        // Assert — the captured rows lead in their original order, the newcomer trails
        Assert.Equal([a, b, added], tracks);
    }

    [Fact]
    public void Begin_ActivatesACleanSession()
    {
        // Arrange
        var (session, _) = NewSession(Track("a"));

        // Act
        session.Begin("Album", "Artist", "2000");

        // Assert
        Assert.True(session.IsActive);
        Assert.False(session.HasUnsavedChanges);
        Assert.Equal("Album", session.OriginalName);
    }

    [Fact]
    public void Rebaseline_AfterEdits_ReadsCleanWithoutProposingSidecars()
    {
        // Arrange
        var track = Track("a");
        var (session, _) = NewSession(track);
        session.Begin("Album", "Artist", "2000");
        track.OriginalSidecar = new TrackSidecar
        {
            Title = "a",
            TrackNumber = 1
        };
        session.EditCollectionName = "Renamed";
        track.Edit.Name = "renamed";
        track.Track.Name = "renamed";

        // Act
        session.Rebaseline("Renamed", "Artist", "2000", null);

        // Assert
        Assert.False(session.HasUnsavedChanges);
        Assert.Null(track.ProposedSidecar);
    }

    [Fact]
    public void Rebaseline_ClearsPendingFolderSync()
    {
        // Arrange
        var (session, _) = NewSession(Track("a"));
        session.Begin("Album", "Artist", "2000");
        session.RequestFolderSync();

        // Act
        session.Rebaseline("Album", "Artist", "2000", null);

        // Assert
        Assert.False(session.FolderSyncPending);
        Assert.False(session.HasUnsavedChanges);
    }

    [Fact]
    public void RequestFolderSync_RaisesDirtyChangedWithoutAnyCallerRemembering()
    {
        // Arrange
        var (session, _) = NewSession(Track("a"));
        session.Begin("Album", "Artist", "2000");
        var dirtyRaised = false;
        session.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(TrackEditSession.CanSave))
            {
                dirtyRaised = true;
            }
        };

        // Act
        session.RequestFolderSync();

        // Assert
        Assert.True(dirtyRaised);
        Assert.True(session.CanSave);
    }

    [Fact]
    public void FolderSyncRequired_OutOfSyncUntilTheUserRequestsIt()
    {
        // Arrange
        var (session, _) = NewSession(Track("a"));
        session.Begin("Album", "Artist", "2000");
        session.FolderOutOfSync = true;
        var offeredBefore = session.FolderSyncRequired;

        // Act
        session.RequestFolderSync();

        // Assert
        Assert.True(offeredBefore);
        Assert.False(session.FolderSyncRequired);
    }

    [Fact]
    public void End_DeactivatesAndLeavesTheRowsWhereTheyAre()
    {
        // Arrange
        var a = Track("a", path: "/pool/a.flac");
        var b = Track("b", path: "/pool/b.flac");
        var (session, tracks) = NewSession(a, b);
        session.Begin("Album", "Artist", "2000");
        tracks.Move(1, 0);

        // Act
        session.End();

        // Assert
        Assert.False(session.IsActive);
        Assert.False(a.IsEditMode);
        Assert.Equal([b, a], tracks);
    }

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
        session.AdoptRelocation(live, snapshot);

        // Assert — the paths moved on the live model, but the session is NOT reported as unsaved: the
        // move re-baselined it rather than reading as a fresh edit.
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
        session.AdoptRelocation(live, snapshot);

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
        session.AdoptRelocation(live, snapshot);

        // Assert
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
        var session = new TrackEditSession(tracks, tracks.Move);
        session.Begin(album.Name, album.Artist, album.Year.ToString());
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

    private static TrackViewModel Track(string name, int index = 1, int disc = 1, string path = "/pool/song.flac")
        => new(new AlbumTrack(path)
        {
            Name = name,
            Index = index,
            DiscNumber = disc
        });

    private static (TrackEditSession Session, ObservableCollection<TrackViewModel> Tracks) NewSession(
        params TrackViewModel[] tracks)
    {
        var collection = new ObservableCollection<TrackViewModel>(tracks);
        return (new TrackEditSession(collection, collection.Move), collection);
    }

    private static TrackEditSession ActiveSession(params TrackViewModel[] tracks)
    {
        var (session, _) = NewSession(tracks);
        session.Begin("Album", "Artist", "2000");
        return session;
    }
}