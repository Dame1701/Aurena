// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Tracks;
using Aurena.Core.Models;
using NSubstitute;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Tests;

// Exercises TrackListViewModel.OnAlbumUpdated through the real view model (see TrackListViewModelHarness):
// a background relocation publishes an AlbumUpdatedEvent carrying the album's new folder and track paths,
// and the open list must adopt them without the just-saved edit session reading back as dirty. These guard
// the wiring — MirrorRelocation + AdoptRelocation are unit-tested separately; here we prove OnAlbumUpdated
// actually calls them.
public sealed class TrackListViewModelTests
{
    [Fact]
    public async Task OnAlbumUpdated_Relocation_MovesOpenAlbumTrackPaths()
    {
        // Arrange
        using var harness = new TrackListViewModelHarness();
        var album = await harness.SeedAndOpenAlbumAsync();

        // Act — the relocation workflow completes and publishes its new-paths snapshot.
        harness.Bus.Publish(TrackListViewModelHarness.RelocatedEvent(album, "New Artist", "New Album"));

        // Assert — the open album (still the same live instance) now points at the new folder, so playback
        // and a subsequent move resolve there rather than the deleted old folder.
        var open = (Models.Album)harness.Vm.SelectedTrackCollection!;
        Assert.Equal("New Artist/New Album", open.DirectoryPath);
        Assert.All(open.Tracks, t => Assert.StartsWith("New Artist/New Album/", t.FilePath));
    }

    [Fact]
    public async Task OnAlbumUpdated_RelocationWhileEditing_DoesNotLeaveSessionFalselyDirty()
    {
        // Arrange — the album is open and the editor sits at a clean just-saved baseline.
        using var harness = new TrackListViewModelHarness();
        var album = await harness.SeedAndOpenAlbumAsync();
        harness.EnterEditModeAtSavedBaseline();
        Assert.False(harness.Vm.Editor.EditSession.HasUnsavedChanges);

        // Act — the background relocation lands, moving the very paths the baseline recorded.
        harness.Bus.Publish(TrackListViewModelHarness.RelocatedEvent(album, "New Artist", "New Album"));

        // Assert — the move re-baselined the session, so exiting the editor won't falsely warn about
        // unsaved changes (the regression).
        Assert.False(harness.Vm.Editor.EditSession.HasUnsavedChanges);
    }

    [Fact]
    public async Task OnAlbumUpdated_RelocationWithPendingEdit_KeepsGenuineChangeDirty()
    {
        // Arrange — a genuine pending rename typed after the save, before the relocation lands.
        using var harness = new TrackListViewModelHarness();
        var album = await harness.SeedAndOpenAlbumAsync();
        harness.EnterEditModeAtSavedBaseline();
        harness.Vm.Editor.EditSession.EditCollectionName = "Renamed Again";
        Assert.True(harness.Vm.Editor.EditSession.HasUnsavedChanges);

        // Act
        harness.Bus.Publish(TrackListViewModelHarness.RelocatedEvent(album, "New Artist", "New Album"));

        // Assert — adopting the move must not swallow the user's pending edit.
        Assert.True(harness.Vm.Editor.EditSession.HasUnsavedChanges);
    }

    // The ListBox can lose its selection while the rows are rebuilt, so re-showing the open album must tell it
    // the selected row again even though the index itself did not change.
    [Fact]
    public async Task ReShowingTheOpenAlbum_ReassertsTheSelectedRowEvenWhenItsIndexIsUnchanged()
    {
        // Arrange
        using var harness = new TrackListViewModelHarness();
        var album = await harness.SeedAndOpenAlbumAsync(2);
        var focusTrackId = harness.Vm.Tracks[1].Track.Id;
        harness.Vm.ShowCollection(album, focusTrackId);
        var raised = new List<string?>();
        harness.Vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        // Act
        harness.Vm.ShowCollection(album, focusTrackId);

        // Assert
        Assert.Equal(1, harness.Vm.SelectedTrackIndex);
        Assert.Contains(nameof(TrackListViewModel.SelectedItemIndex), raised);
    }

    [Fact]
    public async Task ShowInfo_OpensTheTrackInfoDialogThroughThePort()
    {
        // Arrange
        using var harness = new TrackListViewModelHarness();
        await harness.SeedAndOpenAlbumAsync(1);
        var row = harness.Vm.Tracks.Single();
        harness.MediaPool.GetById(row.Track.MediaPoolId).Returns(new MediaPool());
        harness.MediaPool.Resolve(row.Track.MediaPoolId, row.Track.FilePath).Returns("/pool/01.flac");

        // Act
        row.ShowInfoCommand.Execute(null);

        // Assert
        await harness.Dialogs.Received(1)
            .ShowTrackInfoAsync("Track 1", "/pool/01.flac", null, "Old Album", "Old Artist");
    }
}