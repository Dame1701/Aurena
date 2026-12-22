// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI;
using Aurena.UI.Icons;
using Aurena.UI.TrackList;

namespace Albums.Plugin.Tests;

// Guards the row context-action index: an album row must build its actions with the track's POSITION in the
// collection's OrderedTracks, not AlbumTrack.Index (the tag track-number, which is 1-based and can be
// non-contiguous). Passing the track-number would enqueue the wrong track (the one after the selected one).
public sealed class TrackListContextActionIndexTests
{
    [Fact]
    public async Task RowActions_CarryOrderedTracksPosition_NotTagTrackNumber()
    {
        // Arrange — the harness seeds tracks with Index = 1..N (tag numbers), so position ≠ Index.
        var recorder = new RecordingContextAction();
        using var harness = new TrackListViewModelHarness(new TrackContextActions([recorder]));

        // Act — opening the album builds each row's context actions.
        await harness.SeedAndOpenAlbumAsync(trackCount: 3);

        // Assert — for every row the carried index actually addresses that row's track in the collection
        // (OrderedTracks[Index] == Track). This is exactly what makes an enqueue play the right track, and it
        // fails if the tag track-number (1-based) is used as the position.
        Assert.NotEmpty(recorder.Contexts);
        foreach (var context in recorder.Contexts)
        {
            Assert.Equal(context.Track.Id, context.Collection.OrderedTracks[context.Index].Id);
        }

        // And concretely: the first row is position 0 even though its tag track-number is 1.
        var first = recorder.Contexts[0];
        Assert.Equal(0, first.Index);
        Assert.Equal(1, first.Track.Index);
    }

    // Records the context it is asked about for every row, so the test can inspect the index each row carried.
    private sealed class RecordingContextAction : ITrackContextAction
    {
        public List<TrackActionContext> Contexts { get; } = [];

        public string Label => "Rec";

        public IconDescriptor? IconKind => null;

        public int Order => 0;

        public bool CanExecute(TrackActionContext context)
        {
            Contexts.Add(context);
            return true;
        }

        public void Execute(TrackActionContext context)
        {
        }
    }
}