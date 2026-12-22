// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Playlists.Plugin.SmartPlaylists;

namespace Playlists.Plugin.Tests;

public sealed class SmartPlaylistValidatorTests
{
    private readonly SmartPlaylistValidator _validator = new(new TrackPropertyCatalog());

    private static SmartPlaylistDefinition One(Rule rule)
        => new(new RuleGroup(LogicalOperator.And, [
            rule
        ]), [
        ], null);

    [Fact]
    public void Valid_rule_passes()
    {
        var def = One(new Rule(TrackProperty.Rating, FilterOperator.GreaterThanOrEqual, new NumberValue(4)));

        Assert.True(_validator.Validate(def).IsValid);
    }

    [Fact]
    public void Operator_not_valid_for_property_is_rejected()
    {
        // "Contains" is a string operator; Rating is numeric.
        var def = One(new Rule(TrackProperty.Rating, FilterOperator.Contains, new NumberValue(4)));

        Assert.False(_validator.Validate(def).IsValid);
    }

    [Fact]
    public void Value_type_mismatch_is_rejected()
    {
        // Rating is numeric but the value is text.
        var def = One(new Rule(TrackProperty.Rating, FilterOperator.Equals, new TextValue("four")));

        Assert.False(_validator.Validate(def).IsValid);
    }

    [Fact]
    public void Zero_max_tracks_is_rejected()
    {
        var def = new SmartPlaylistDefinition(RuleGroup.Empty(), [], 0);

        Assert.False(_validator.Validate(def).IsValid);
    }

    [Fact]
    public void Null_max_tracks_is_allowed()
    {
        var def = new SmartPlaylistDefinition(RuleGroup.Empty(), [], null);

        Assert.True(_validator.Validate(def).IsValid);
    }

    [Fact]
    public void Date_property_accepts_relative_value()
    {
        var def = One(new Rule(
            TrackProperty.LastPlayed, FilterOperator.WithinLast, new RelativeDateValue(30, DateUnit.Days)));

        Assert.True(_validator.Validate(def).IsValid);
    }
}