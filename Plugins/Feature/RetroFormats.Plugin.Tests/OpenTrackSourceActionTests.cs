// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Aurena.Testing;
using Aurena.UI.TrackList;
using Microsoft.Extensions.Logging.Abstractions;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Library;

namespace RetroFormats.Plugin.Tests;

// The "Open source" row action must offer itself only for a retro subsong being viewed away from its retro
// collection (a playlist, the queue, a search result) — so a subsong's own collection view never lists a
// redundant entry, and a foreign (album/other-source) row never gets it. CanExecute is pure, so its
// collaborators go unused here.
public sealed class OpenTrackSourceActionTests
{
    private static OpenTrackSourceAction NewAction()
        => new(null!, null!, null!, NullLogger<OpenTrackSourceAction>.Instance);

    [Fact]
    public void CanExecute_true_for_a_retro_track_shown_outside_its_collection()
    {
        var track = new RetroTrack("tune.sid");
        var host = new TrackCollection
        {
            CollectionId = Guid.NewGuid(),
            OrderedTracks = [track]
        };

        Assert.True(NewAction().CanExecute(new TrackActionContext(track, host, 0)));
    }

    [Fact]
    public void CanExecute_false_when_the_track_is_already_in_its_collection()
    {
        var track = new RetroTrack("tune.sid");
        var collection = new RetroTrackCollection
        {
            CollectionId = Guid.NewGuid()
        };

        Assert.False(NewAction().CanExecute(new TrackActionContext(track, collection, 0)));
    }

    [Fact]
    public void CanExecute_false_for_a_non_retro_track()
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