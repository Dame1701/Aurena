// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.TypedIds;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.LoudnessAnalysis;

namespace RetroFormats.Plugin.Tests;

// Retro's loudness enumeration: a module file (with its several subsongs) is one analysis group, keyed by the
// single retro source, so the module's loudness is combined across every subsong. The resume unit is the
// whole module — any pending subsong pulls the whole file in; a fully-deep module is dropped.
public sealed class RetroLoudnessGroupsTests
{
    private static RetroTrack Subsong(string file, int index, double seconds)
        => new(file) { SubsongIndex = index, Duration = TimeSpan.FromSeconds(seconds) };

    [Fact]
    public void Build_groups_a_modules_subsongs_together_keyed_by_the_retro_source()
    {
        var a0 = Subsong("Cybernoid.sid", 0, 90);
        var a1 = Subsong("Cybernoid.sid", 1, 60);
        var b0 = Subsong("Sanxion.sid", 0, 200);

        var parameters = RetroLoudnessGroups.Build([a0, a1, b0], _ => true);

        Assert.NotNull(parameters);
        Assert.Equal(2, parameters.Groups.Length);
        Assert.All(parameters.Groups, g => Assert.Equal(RetroTrack.Source, g.SourceId));

        var cybernoid = parameters.Groups.Single(g => g.Tracks.Length == 2);
        Assert.Contains(cybernoid.Tracks, t => t.TrackId == a0.Id);
        Assert.Contains(cybernoid.Tracks, t => t.TrackId == a1.Id);

        var sanxion = parameters.Groups.Single(g => g.Tracks.Length == 1);
        Assert.Equal(b0.Id, sanxion.Tracks[0].TrackId);
        Assert.Equal(TimeSpan.FromSeconds(200), sanxion.Tracks[0].Duration);
    }

    [Fact]
    public void Build_pulls_in_a_whole_module_when_any_subsong_needs_deep_analysis()
    {
        var done = Subsong("Delta.sid", 0, 100);
        var pending = Subsong("Delta.sid", 1, 100);

        // Only the second subsong still needs analysis, but album gain needs the whole module.
        var parameters = RetroLoudnessGroups.Build([done, pending], id => id == pending.Id);

        Assert.NotNull(parameters);
        var module = Assert.Single(parameters.Groups);
        Assert.Equal(2, module.Tracks.Length);
    }

    [Fact]
    public void Build_drops_a_fully_deep_analysed_module()
    {
        var a0 = Subsong("Lightforce.sid", 0, 80);
        var a1 = Subsong("Lightforce.sid", 1, 80);

        Assert.Null(RetroLoudnessGroups.Build([a0, a1], _ => false));
    }

    [Fact]
    public void Build_returns_null_for_no_tracks()
    {
        Assert.Null(RetroLoudnessGroups.Build([], _ => true));
    }

    [Fact]
    public void Build_excludes_subsongs_with_no_known_length()
    {
        // A SID whose subsongs have no HVSC length render nothing — Duration is zero. They can't be analysed,
        // so they must not be put in a group (attempting them only spams "no known length" errors).
        var playable = Subsong("Ping_Pong.sid", 0, 120);
        var noLength = Subsong("Ping_Pong.sid", 17, 0);

        var parameters = RetroLoudnessGroups.Build([playable, noLength], _ => true);

        Assert.NotNull(parameters);
        var module = Assert.Single(parameters.Groups);
        Assert.Equal([playable.Id], module.Tracks.Select(t => t.TrackId));
    }

    [Fact]
    public void Build_drops_a_module_whose_subsongs_all_lack_a_length()
    {
        // The HVSC path isn't set, so every subsong is zero-length: nothing renderable, so no group at all
        // (rather than a group that fails every track).
        var a0 = Subsong("Ping_Pong.sid", 17, 0);
        var a1 = Subsong("Ping_Pong.sid", 18, 0);

        Assert.Null(RetroLoudnessGroups.Build([a0, a1], _ => true));
    }
}
