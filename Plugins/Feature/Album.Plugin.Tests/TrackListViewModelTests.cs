// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Tests;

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
        var album = await harness.SeedAndOpenAlbumAsync(3);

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
        var album = await harness.SeedAndOpenAlbumAsync(3);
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
        var album = await harness.SeedAndOpenAlbumAsync(3);
        harness.EnterEditModeAtSavedBaseline();
        harness.Vm.Editor.EditSession.EditCollectionName = "Renamed Again";
        Assert.True(harness.Vm.Editor.EditSession.HasUnsavedChanges);

        // Act
        harness.Bus.Publish(TrackListViewModelHarness.RelocatedEvent(album, "New Artist", "New Album"));

        // Assert — adopting the move must not swallow the user's pending edit.
        Assert.True(harness.Vm.Editor.EditSession.HasUnsavedChanges);
    }
}
