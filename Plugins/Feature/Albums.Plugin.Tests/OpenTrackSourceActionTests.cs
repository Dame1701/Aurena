// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Models;
using Albums.Plugin.Tracks;
using Aurena.Core.Models;
using Aurena.Testing;
using Aurena.UI.TrackList;
using Microsoft.Extensions.Logging.Abstractions;

namespace Albums.Plugin.Tests;

// The "Open source" row action must offer itself only for an album track being viewed away from its album
// (a playlist, the queue, a search result) — so a track's own album view never lists a redundant entry, and
// a foreign (retro/other-source) row never gets it. CanExecute is pure, so its collaborators go unused here.
public sealed class OpenTrackSourceActionTests
{
    private static OpenTrackSourceAction NewAction()
        => new(null!, null!, null!, NullLogger<OpenTrackSourceAction>.Instance);

    [Fact]
    public void CanExecute_true_for_an_album_track_shown_outside_its_album()
    {
        var track = new AlbumTrack("a.flac");
        var host = new TrackCollection
        {
            CollectionId = Guid.NewGuid(),
            OrderedTracks = [track]
        };

        Assert.True(NewAction().CanExecute(new TrackActionContext(track, host, 0)));
    }

    [Fact]
    public void CanExecute_false_when_the_track_is_already_in_its_album()
    {
        var track = new AlbumTrack("a.flac");
        var album = new Album("Animals", "Pink Floyd", 1977)
        {
            OrderedTracks = [track]
        };

        Assert.False(NewAction().CanExecute(new TrackActionContext(track, album, 0)));
    }

    [Fact]
    public void CanExecute_false_for_a_non_album_track()
    {
        var track = SharedTestData.Track();
        var host = new TrackCollection
        {
            CollectionId = Guid.NewGuid(),
            OrderedTracks = [track]
        };

        Assert.False(NewAction().CanExecute(new TrackActionContext(track, host, 0)));
    }
}