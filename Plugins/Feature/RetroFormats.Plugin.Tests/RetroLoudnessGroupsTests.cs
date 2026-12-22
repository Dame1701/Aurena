// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.LoudnessAnalysis;

namespace RetroFormats.Plugin.Tests;

// Retro's loudness enumeration: a module file (with its several subsongs) is one analysis group, keyed by the
// single retro source, so the module's loudness is combined across every subsong. The resume unit is the
// whole module — any pending subsong pulls the whole file in; a fully-deep module is dropped.
public sealed class RetroLoudnessGroupsTests
{
    private static RetroLoudnessTrack Subsong(string file, double seconds, int subsongIndex = 0)
        => new(TrackId.Generate(), MediaPoolId.Generate(), file, TimeSpan.FromSeconds(seconds), subsongIndex);

    [Fact]
    public void Build_orders_modules_and_their_subsongs_the_way_the_track_list_shows_them()
    {
        // The group order is the order the measurer works through them, and each committed group lights its
        // rows' badges — so an out-of-order enumeration makes the badges fill in at random. The retro track
        // list draws RetroTrackOrdering's sequence (files alphabetical, subsongs by index), so that is what
        // the groups must carry. Fed in deliberately shuffled: the repository read has no ORDER BY.
        var sanxion1 = Subsong("Sanxion.sid", 90, 1);
        var cybernoid2 = Subsong("Cybernoid.sid", 60, 2);
        var sanxion0 = Subsong("Sanxion.sid", 90, 0);
        var cybernoid0 = Subsong("Cybernoid.sid", 60, 0);

        var groups = RetroLoudnessGroups.Build([sanxion1, cybernoid2, sanxion0, cybernoid0], _ => true);

        // Files alphabetical…
        Assert.Equal(
            ["Cybernoid.sid", "Sanxion.sid"],
            groups.Select(g => g.Tracks[0].FilePath));

        // …and each file's subsongs by index.
        Assert.Equal([cybernoid0.Id, cybernoid2.Id], groups[0].Tracks.Select(t => t.TrackId));
        Assert.Equal([sanxion0.Id, sanxion1.Id], groups[1].Tracks.Select(t => t.TrackId));
    }

    [Fact]
    public void Build_groups_a_modules_subsongs_together_keyed_by_the_retro_source()
    {
        var a0 = Subsong("Cybernoid.sid", 90);
        var a1 = Subsong("Cybernoid.sid", 60);
        var b0 = Subsong("Sanxion.sid", 200);

        var groups = RetroLoudnessGroups.Build([a0, a1, b0], _ => true);

        Assert.Equal(2, groups.Length);
        Assert.All(groups, g => Assert.Equal(RetroTrack.Source, g.SourceId));

        var cybernoid = groups.Single(g => g.Tracks.Length == 2);
        Assert.Contains(cybernoid.Tracks, t => t.TrackId == a0.Id);
        Assert.Contains(cybernoid.Tracks, t => t.TrackId == a1.Id);

        var sanxion = groups.Single(g => g.Tracks.Length == 1);
        Assert.Equal(b0.Id, sanxion.Tracks[0].TrackId);
        Assert.Equal(TimeSpan.FromSeconds(200), sanxion.Tracks[0].Duration);
    }

    [Fact]
    public void Build_pulls_in_a_whole_module_when_any_subsong_needs_deep_analysis()
    {
        var done = Subsong("Delta.sid", 100);
        var pending = Subsong("Delta.sid", 100);

        // Only the second subsong still needs analysis, but album gain needs the whole module.
        var groups = RetroLoudnessGroups.Build([done, pending], id => id == pending.Id);

        var module = Assert.Single(groups);
        Assert.Equal(2, module.Tracks.Length);
    }

    [Fact]
    public void Build_drops_a_fully_deep_analysed_module()
    {
        var a0 = Subsong("Lightforce.sid", 80);
        var a1 = Subsong("Lightforce.sid", 80);

        Assert.Empty(RetroLoudnessGroups.Build([a0, a1], _ => false));
    }

    [Fact]
    public void Build_returns_no_groups_for_no_tracks()
    {
        Assert.Empty(RetroLoudnessGroups.Build([], _ => true));
    }

    [Fact]
    public void Build_excludes_subsongs_with_no_known_length()
    {
        // A SID whose subsongs have no HVSC length render nothing — Duration is zero. They can't be analysed,
        // so they must not be put in a group (attempting them only spams "no known length" errors).
        var playable = Subsong("Ping_Pong.sid", 120);
        var noLength = Subsong("Ping_Pong.sid", 0);

        var groups = RetroLoudnessGroups.Build([playable, noLength], _ => true);

        var module = Assert.Single(groups);
        Assert.Equal([playable.Id], module.Tracks.Select(t => t.TrackId));
    }

    [Fact]
    public void Build_drops_a_module_whose_subsongs_all_lack_a_length()
    {
        // The HVSC path isn't set, so every subsong is zero-length: nothing renderable, so no group at all
        // (rather than a group that fails every track).
        var a0 = Subsong("Ping_Pong.sid", 0);
        var a1 = Subsong("Ping_Pong.sid", 0);

        Assert.Empty(RetroLoudnessGroups.Build([a0, a1], _ => true));
    }
}