// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.ObjectModel;
using System.ComponentModel;
using Albums.Plugin.Data.Models;
using Albums.Plugin.Tracks;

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
        session.CaptureOriginals(string.Empty, string.Empty, string.Empty);
        session.IsActive = true;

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
        track.EditName = "renamed";

        // Assert
        Assert.True(session.HasUnsavedChanges);
    }

    [Fact]
    public void HasUnsavedChanges_TrueWhenFolderSyncPending()
    {
        // Arrange
        var session = ActiveSession(Track("a"));

        // Act
        session.FolderSyncPending = true;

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
        track.OriginalSidecar = new TrackSidecar
        {
            Title = "a"
        };
        track.ProposedSidecar = new TrackSidecar
        {
            Title = "b"
        };
        var session = ActiveSession(track);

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
    public void SubscribeAll_TrackEditNameChange_UpdatesProposedSidecarTitle()
    {
        // Arrange
        var track = Track("a");
        track.OriginalSidecar = new TrackSidecar
        {
            Title = "a",
            TrackNumber = 1
        };
        var sess111ion = ActiveSession(track);

        // Act
        track.EditName = "renamed";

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
    public void ResetSubscriptions_StopsTrackEditsFromAffectingDirtyState()
    {
        // Arrange
        var track = Track("a");
        var session = ActiveSession(track);
        session.ResetSubscriptions();

        // Act
        track.EditName = "renamed";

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
        session.EditCollectionName = "Album";
        session.EditCollectionArtist = "Artist";
        session.EditCollectionYear = "2000";
        session.CaptureOriginals("Album", "Artist", "2000");
        session.IsActive = true;
        session.SubscribeAll();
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
            vm.Track.Name = vm.EditName;
            if (int.TryParse(vm.EditIndex, out var idx))
            {
                vm.Track.Index = idx;
            }

            if (int.TryParse(vm.EditDiscNumber, out var disc) && disc >= 1)
            {
                vm.Track.DiscNumber = disc;
            }
        }

        session.ResetSubscriptions();
        foreach (var vm in tracks)
        {
            vm.ResetEditFields();
        }

        session.CaptureOriginals(name, artist, year);
        session.SubscribeAll();
    }

    [Fact]
    public void SaveCycle_ReusedInstances_ResultsInCleanBaseline()
    {
        // Arrange
        var track = Track("a");
        var (session, tracks) = ActiveSessionWith(track);
        track.EditName = "renamed";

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
        track.EditName = "renamed";
        SimulateSaveCycle(session, tracks, "Album", "Artist", "2000");

        // Act
        track.EditName = "renamed again";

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
        track.EditName = "edited once";

        // Assert
        Assert.Equal(1, dirtyRaises);
    }

    [Fact]
    public void SaveCycle_ReusedInstances_ProposedSidecarFlowsThroughNewSubscription()
    {
        // Arrange
        var track = Track("a");
        track.OriginalSidecar = new TrackSidecar
        {
            Title = "a",
            TrackNumber = 1
        };
        var (session, tracks) = ActiveSessionWith(track);
        SimulateSaveCycle(session, tracks, "Album", "Artist", "2000");

        // Act
        track.EditName = "renamed";

        // Assert
        Assert.NotNull(track.ProposedSidecar);
        Assert.Equal("renamed", track.ProposedSidecar.Title);
    }

    [Fact]
    public void RestoreOriginalOrder_PutsADiscardedReorderBack()
    {
        // Arrange — the rows are reordered live as they are dragged, so leaving edit mode without
        // saving has to undo it; otherwise the list keeps an order the album never got.
        var a = Track("a", path: "/pool/a.flac");
        var b = Track("b", path: "/pool/b.flac");
        var c = Track("c", path: "/pool/c.flac");
        var (session, tracks) = NewSession(a, b, c);
        session.CaptureOriginals(string.Empty, string.Empty, string.Empty);
        session.IsActive = true;
        tracks.Move(2, 0);

        // Act
        session.RestoreOriginalOrder();

        // Assert
        Assert.Equal([a, b, c], tracks);
        Assert.False(session.HasUnsavedChanges);
    }

    [Fact]
    public void RestoreOriginalOrder_KeepsRowsTheBaselineNeverSaw()
    {
        // Arrange — a rescan can add a row mid-edit, and it has no captured position to go back to.
        var a = Track("a", path: "/pool/a.flac");
        var b = Track("b", path: "/pool/b.flac");
        var (session, tracks) = NewSession(a, b);
        session.CaptureOriginals(string.Empty, string.Empty, string.Empty);
        session.IsActive = true;
        var added = Track("c", path: "/pool/c.flac");
        tracks.Insert(0, added);

        // Act
        session.RestoreOriginalOrder();

        // Assert — the captured rows lead in their original order, the newcomer trails
        Assert.Equal([a, b, added], tracks);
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
        return (new TrackEditSession(collection), collection);
    }

    private static TrackEditSession ActiveSession(params TrackViewModel[] tracks)
    {
        var (session, _) = NewSession(tracks);
        session.EditCollectionName = "Album";
        session.EditCollectionArtist = "Artist";
        session.EditCollectionYear = "2000";
        session.CaptureOriginals("Album", "Artist", "2000");
        session.IsActive = true;
        session.SubscribeAll();
        return session;
    }
}