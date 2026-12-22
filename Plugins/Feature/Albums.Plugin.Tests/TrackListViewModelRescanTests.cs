// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Tests;

// A rescan that finds a new file must land in the album the user is looking at. Two ways it failed to:
// the rows never rebuilt, so the track stayed invisible until the view was reopened; and the collection
// behind those rows stayed the pre-rescan album, so double-clicking the new row published an index past
// the end of it and AudioPlayService rejected the event ("index 1 is out of range for collection … with
// 1 track(s)"). Both only cleared on an app restart.
public sealed class TrackListViewModelRescanTests
{
    [Fact]
    public async Task ARescanThatFindsANewFile_AddsItToTheOpenAlbumsRows()
    {
        // Arrange
        using var harness = new TrackListViewModelHarness();
        var album = await harness.SeedAndOpenAlbumAsync(1);

        // Act
        await harness.RescanAddsTrackAsync(album, "02.ape");

        // Assert
        Assert.Equal(2, harness.Vm.Tracks.Count);
    }

    [Fact]
    public async Task ARescanThatFindsANewFile_KeepsTheCollectionBehindTheRowsInStep()
    {
        // Arrange
        using var harness = new TrackListViewModelHarness();
        var album = await harness.SeedAndOpenAlbumAsync(1);

        // Act
        await harness.RescanAddsTrackAsync(album, "02.ape");

        // Assert — the rows are indexes into this collection, so it is the one the play request carries
        Assert.NotNull(harness.Vm.SelectedTrackCollection);
        Assert.Equal(harness.Vm.Tracks.Count, harness.Vm.SelectedTrackCollection.OrderedTracks.Count);
    }

    // The track count is the same either side of this one, so a reload gated on the count alone skips it and
    // the row keeps naming — and pointing at — a file that is no longer on disk.
    [Fact]
    public async Task ARescanThatReplacedAFile_ShowsTheFileThatReplacedIt()
    {
        // Arrange
        using var harness = new TrackListViewModelHarness();
        var album = await harness.SeedAndOpenAlbumAsync(2);

        // Act
        await harness.RescanReplacesLastTrackAsync(album, "02.ape");

        // Assert
        Assert.Equal(2, harness.Vm.Tracks.Count);
        Assert.Contains(harness.Vm.Tracks, row => row.Track.FilePath.EndsWith("02.ape", StringComparison.Ordinal));
        Assert.DoesNotContain(
            harness.Vm.Tracks, row => row.Track.FilePath.EndsWith("02.flac", StringComparison.Ordinal));
    }

    // The reload re-reads the album through the shared hydration cache, which a *different* subscriber
    // evicts. Bus queues are keyed by subscriber instance, so for one event there is no ordering between the
    // two: a reload that trusted the cache could be handed the copy from before the change and rebuild the
    // rows from it, leaving the same staleness the reload exists to clear.
    [Fact]
    public async Task AReloadIsNotServedTheCopyCachedBeforeTheChange()
    {
        // Arrange — the database has moved on and the store has not been told
        using var harness = new TrackListViewModelHarness();
        var album = await harness.SeedAndOpenAlbumAsync(1);
        var changed = await harness.AddTrackToDatabaseAsync(album, "02.ape");

        // Act — the host re-broadcasts the album with its real track set (a re-open, or remote browse)
        harness.Bus.Publish(
            new MediaBrowserTrackCollectionChangedEvent(Models.AlbumSnapshot.From(changed), null));

        // Assert
        Assert.Equal(2, harness.Vm.Tracks.Count);
    }

    [Fact]
    public async Task PlayingATrackARescanAdded_PublishesACollectionThatContainsIt()
    {
        // Arrange
        using var harness = new TrackListViewModelHarness();
        var album = await harness.SeedAndOpenAlbumAsync(1);
        await harness.RescanAddsTrackAsync(album, "02.ape");

        // Act
        harness.Vm.ItemDoubleClickedCommand.Execute(1);

        // Assert
        var trackChange = Assert.Single(harness.Bus.Published.OfType<MediaEngineTrackChangedEvent>());
        Assert.Equal(1, trackChange.NewTrackIndex);
        Assert.True(
            trackChange.NewTrackIndex < trackChange.TrackCollection.OrderedTracks.Count,
            $"index {trackChange.NewTrackIndex} is out of range for a collection with "
            + $"{trackChange.TrackCollection.OrderedTracks.Count} track(s)");
    }

    // The reload re-reads the album from the store, and the user can open another one while that read is in
    // flight. Applying the result then would put the old album's rows under the new album's header, with
    // play indexes pointing into a collection that is no longer the one shown.
    [Fact]
    public async Task AReloadThatFinishesAfterAnotherAlbumWasOpened_LeavesTheNewAlbumAlone()
    {
        // Arrange
        using var harness = new TrackListViewModelHarness();
        var album = await harness.SeedAndOpenAlbumAsync(1);
        var otherAlbum = await harness.SeedAlbumAsync(2, "Other Album");
        var changed = await harness.AddTrackToDatabaseAsync(album, "02.ape");
        harness.DatabaseGate.Arm();
        var reload = Task.Run(() => harness.Bus.Publish(
            new MediaBrowserTrackCollectionChangedEvent(Models.AlbumSnapshot.From(changed), null)));
        await harness.DatabaseGate.Reached;

        // Act
        harness.Vm.ShowCollection(otherAlbum, null);
        harness.DatabaseGate.Release();
        await reload;

        // Assert
        Assert.Equal(otherAlbum.CollectionId, harness.Vm.SelectedTrackCollection?.CollectionId);
        Assert.Equal(2, harness.Vm.Tracks.Count);
        Assert.All(harness.Vm.Tracks, row => Assert.Equal(otherAlbum.Id, row.Track.AlbumId));
    }
}
