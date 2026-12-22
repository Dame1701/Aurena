// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Playlists.Plugin.SmartPlaylists;

namespace Playlists.Plugin.Tests;

// The built-in smart playlists are re-evaluated (query + per-track resolve) on every library load, so each
// must be bounded — an uncapped match set resolves the whole library. These pin that contract.
public sealed class BuiltInSmartPlaylistsTests
{
    [Fact]
    public void Every_builtin_is_bounded_by_a_max_tracks_cap()
    {
        var builtIns = new BuiltInSmartPlaylists().CreateAll();

        Assert.NotEmpty(builtIns);
        foreach (var playlist in builtIns)
        {
            var definition = SmartPlaylistSerializer.Deserialize(playlist.SmartRules);
            Assert.NotNull(definition);
            Assert.True(definition!.MaxTracks is > 0, $"'{playlist.Name}' must have a positive MaxTracks cap.");
        }
    }

    [Theory]
    [InlineData("Never Played")]
    [InlineData("Forgotten Favourites")]
    public void Capped_builtins_define_a_sort_so_the_cap_picks_a_meaningful_subset(string name)
    {
        var playlist = new BuiltInSmartPlaylists().CreateAll().Single(p => p.Name == name);

        var definition = SmartPlaylistSerializer.Deserialize(playlist.SmartRules);

        Assert.NotEmpty(definition!.Sorts);
    }
}