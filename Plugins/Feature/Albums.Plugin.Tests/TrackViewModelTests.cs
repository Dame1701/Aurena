// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.ComponentModel;
using Albums.Plugin.Data.Models;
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

    private static List<string?> Changes(TrackViewModel vm)
    {
        var raised = new List<string?>();
        ((INotifyPropertyChanged)vm).PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        return raised;
    }
}