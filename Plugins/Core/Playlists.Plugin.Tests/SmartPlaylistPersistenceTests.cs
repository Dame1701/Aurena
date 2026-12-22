// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Playlists.Plugin.SmartPlaylists;

namespace Playlists.Plugin.Tests;

public sealed class SmartPlaylistPersistenceTests
{
    private readonly SmartPlaylistValidator _validator = new(new TrackPropertyCatalog());

    [Fact]
    public void Definition_round_trips_through_json()
    {
        var definition = new SmartPlaylistDefinition(
            new RuleGroup(LogicalOperator.And,
            [
                new Rule(TrackProperty.Genre, FilterOperator.Equals, new TextValue("Rock")),
                new Rule(TrackProperty.Rating, FilterOperator.GreaterThanOrEqual, new NumberValue(4)),
                new Rule(TrackProperty.LastPlayed, FilterOperator.WithinLast, new RelativeDateValue(30, DateUnit.Days))
            ]),
            [new SortDefinition(TrackProperty.LastPlayed, true)],
            100);

        var json = SmartPlaylistSerializer.Serialize(definition);
        var restored = SmartPlaylistSerializer.Deserialize(json);

        // Records don't deep-compare their list members, so assert structural stability by re-serialising.
        Assert.NotNull(restored);
        Assert.Equal(json, SmartPlaylistSerializer.Serialize(restored!));
    }

    [Fact]
    public void Deserialize_returns_null_for_null_or_blank()
    {
        Assert.Null(SmartPlaylistSerializer.Deserialize(null));
        Assert.Null(SmartPlaylistSerializer.Deserialize(""));
    }

    [Fact]
    public void Deserialize_returns_null_for_garbage()
    {
        Assert.Null(SmartPlaylistSerializer.Deserialize("not json"));
    }

    [Fact]
    public void Built_in_playlists_are_smart_valid_and_stable()
    {
        var provider = new BuiltInSmartPlaylists();

        var first = provider.CreateAll();
        var second = provider.CreateAll();

        Assert.NotEmpty(first);
        foreach (var playlist in first)
        {
            Assert.True(playlist.IsSmart);
            Assert.True(playlist.IsBuiltIn);

            var definition = SmartPlaylistSerializer.Deserialize(playlist.SmartRules);
            Assert.NotNull(definition);
            Assert.True(_validator.Validate(definition!).IsValid);
        }

        // Ids are stable across calls so a built-in keeps its identity.
        Assert.Equal(first.Select(p => p.Id), second.Select(p => p.Id));
    }
}