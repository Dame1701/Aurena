// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.ComponentModel;
using Albums.Plugin.Data.Models;
using Albums.Plugin.Metadata;
using Albums.Plugin.Tracks;

namespace Albums.Plugin.Tests;

// ApplyMbRecordingId is what makes the view-mode fingerprint badge appear immediately after a save:
// it stamps the id onto the in-memory track and raises IsFingerprinted, so the row updates without
// waiting for the album to be re-hydrated from the database.
public class TrackViewModelTests
{
    [Fact]
    public void ApplyMbRecordingId_SetsIdAndRaisesIsFingerprinted()
    {
        // Arrange — a track with no recording id is not yet "fingerprinted".
        var vm = new TrackViewModel(new AlbumTrack("a.flac"));
        Assert.False(vm.IsFingerprinted);
        var raised = Changes(vm);

        // Act
        vm.ApplyMbRecordingId("rec-1");

        // Assert
        Assert.Equal("rec-1", vm.Track.MbRecordingId);
        Assert.True(vm.IsFingerprinted);
        Assert.Contains(nameof(TrackViewModel.IsFingerprinted), raised);
    }

    [Fact]
    public void ApplyMbRecordingId_EmptyOrNull_IsNoOp_AndKeepsExistingId()
    {
        // A plain metadata save (no sidecar id) must not clear an id already on the track.
        var vm = new TrackViewModel(new AlbumTrack("a.flac")
        {
            MbRecordingId = "rec-keep"
        });
        var raised = Changes(vm);

        vm.ApplyMbRecordingId(null);
        vm.ApplyMbRecordingId("");

        Assert.Equal("rec-keep", vm.Track.MbRecordingId);
        Assert.DoesNotContain(nameof(TrackViewModel.IsFingerprinted), raised);
    }

    [Fact]
    public void ApplyMbRecordingId_UnchangedId_DoesNotRaise()
    {
        // Re-applying the same id is a no-op — no redundant change notification.
        var vm = new TrackViewModel(new AlbumTrack("a.flac")
        {
            MbRecordingId = "rec-1"
        });
        var raised = Changes(vm);

        vm.ApplyMbRecordingId("rec-1");

        Assert.DoesNotContain(nameof(TrackViewModel.IsFingerprinted), raised);
    }

    [Fact]
    public void ApplyEditToTrack_WritesTheEditedFieldsOntoTheTrack()
    {
        // Arrange
        var vm = new TrackViewModel(new AlbumTrack("a.flac") { Name = "song", Index = 1, DiscNumber = 1 });
        vm.Edit.Name = "New Title";
        vm.Edit.Index = "7";
        vm.Edit.DiscNumber = "2";

        // Act
        vm.ApplyEditToTrack();

        // Assert
        Assert.Equal("New Title", vm.Track.Name);
        Assert.Equal(7, vm.Track.Index);
        Assert.Equal(2, vm.Track.DiscNumber);
    }

    [Fact]
    public void ApplyEditToTrack_NonNumericIndex_LeavesTrackIndexUnchanged()
    {
        // Arrange
        var vm = new TrackViewModel(new AlbumTrack("a.flac") { Name = "song", Index = 9, DiscNumber = 1 });
        vm.Edit.Index = string.Empty;

        // Act
        vm.ApplyEditToTrack();

        // Assert
        Assert.Equal(9, vm.Track.Index);
    }

    [Fact]
    public void ApplyEditToTrack_StampsRecordingIdFromSidecar()
    {
        // Arrange
        var vm = new TrackViewModel(new AlbumTrack("a.flac") { Name = "song", Index = 1, DiscNumber = 1 })
        {
            ProposedSidecar = new TrackSidecar { Title = "song", MbRecordingId = "rec-123" }
        };

        // Act
        vm.ApplyEditToTrack();

        // Assert
        Assert.Equal("rec-123", vm.Track.MbRecordingId);
        Assert.True(vm.IsFingerprinted);
    }

    [Fact]
    public void HasSidecarChanges_NoProposal_IsFalse()
    {
        // Arrange
        var vm = new TrackViewModel(new AlbumTrack("a.flac"));
        vm.OriginalSidecar = new TrackSidecar { Title = "song" };

        // Act / Assert
        Assert.False(vm.HasSidecarChanges);
    }

    [Fact]
    public void HasSidecarChanges_ProposalWithNothingSaved_IsTrue()
    {
        // Arrange
        var vm = new TrackViewModel(new AlbumTrack("a.flac"));
        vm.ProposedSidecar = new TrackSidecar { Title = "song" };

        // Act / Assert
        Assert.True(vm.HasSidecarChanges);
    }

    [Fact]
    public void HasSidecarChanges_ProposalEqualToTheSavedOne_IsFalse_AndADifferentTitleIsTrue()
    {
        // Arrange
        var vm = new TrackViewModel(new AlbumTrack("a.flac"));
        vm.OriginalSidecar = new TrackSidecar { Title = "song", Genres = ["Rock"] };
        vm.ProposedSidecar = new TrackSidecar { Title = "song", Genres = ["rock"] };
        Assert.False(vm.HasSidecarChanges);

        // Act
        vm.ProposedSidecar = new TrackSidecar { Title = "other", Genres = ["Rock"] };

        // Assert
        Assert.True(vm.HasSidecarChanges);
    }

    private static List<string?> Changes(TrackViewModel vm)
    {
        var raised = new List<string?>();
        ((INotifyPropertyChanged)vm).PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        return raised;
    }
}