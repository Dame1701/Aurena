// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Playlists.Plugin.SmartPlaylists;

namespace Playlists.Plugin.Tests;

public sealed class SmartPlaylistEngineTests : SmartPlaylistEngineTestBase
{
    [Fact]
    public async Task Genre_rule_matches_via_exists_subquery()
    {
        SeedTrack("Rock One", genres: ["Rock"]);
        SeedTrack("Rock Two", genres: ["Rock", "Metal"]);
        SeedTrack("Jazz One", genres: ["Jazz"]);

        var def = Where(Rule(TrackProperty.Genre, FilterOperator.Equals, new TextValue("Rock")));

        Assert.Equal(2, await NewEngine().CountAsync(def));
    }

    [Fact]
    public async Task Rating_rule_filters_on_the_index_column()
    {
        SeedTrack("Five", rating: 5);
        SeedTrack("Four", rating: 4);
        SeedTrack("Three", rating: 3);
        SeedTrack("Unrated");

        var def = Where(Rule(TrackProperty.Rating, FilterOperator.GreaterThanOrEqual, new NumberValue(4)));

        Assert.Equal(2, await NewEngine().CountAsync(def));
    }

    [Fact]
    public async Task PlayCount_zero_matches_never_played_tracks()
    {
        SeedTrack("Played", playCount: 3);
        SeedTrack("NeverA");
        SeedTrack("NeverB");

        var def = Where(Rule(TrackProperty.PlayCount, FilterOperator.Equals, new NumberValue(0)));

        var keys = await NewEngine().ExecuteAsync(def);
        Assert.Equal(2, keys.Count);
    }

    [Fact]
    public async Task LastPlayed_within_last_window_uses_relative_date()
    {
        SeedTrack("Recent", lastPlayed: DateTime.UtcNow.AddDays(-5), playCount: 1);
        SeedTrack("Old", lastPlayed: DateTime.UtcNow.AddDays(-90), playCount: 1);
        SeedTrack("NeverPlayed");

        var def = Where(Rule(
            TrackProperty.LastPlayed, FilterOperator.WithinLast, new RelativeDateValue(30, DateUnit.Days)));

        var keys = await NewEngine().ExecuteAsync(def);
        Assert.Single(keys);
    }

    [Fact]
    public async Task LastPlayed_not_within_last_includes_never_played()
    {
        SeedTrack("Recent", lastPlayed: DateTime.UtcNow.AddDays(-5), playCount: 1);
        SeedTrack("Old", lastPlayed: DateTime.UtcNow.AddDays(-200), playCount: 1);
        SeedTrack("NeverPlayed");

        var def = Where(Rule(
            TrackProperty.LastPlayed, FilterOperator.NotWithinLast, new RelativeDateValue(6, DateUnit.Months)));

        // Old + NeverPlayed both qualify; Recent does not.
        Assert.Equal(2, await NewEngine().CountAsync(def));
    }

    [Fact]
    public async Task DateAdded_within_last_window()
    {
        SeedTrack("New", dateAdded: DateTime.UtcNow.AddDays(-2));
        SeedTrack("Older", dateAdded: DateTime.UtcNow.AddDays(-40));

        var def = Where(Rule(
            TrackProperty.DateAdded, FilterOperator.WithinLast, new RelativeDateValue(14, DateUnit.Days)));

        Assert.Equal(1, await NewEngine().CountAsync(def));
    }

    [Fact]
    public async Task And_combines_rules()
    {
        SeedTrack("Match", genres: ["Rock"], rating: 5);
        SeedTrack("WrongGenre", genres: ["Jazz"], rating: 5);
        SeedTrack("LowRating", genres: ["Rock"], rating: 2);

        var def = Where(
            Rule(TrackProperty.Genre, FilterOperator.Equals, new TextValue("Rock")),
            Rule(TrackProperty.Rating, FilterOperator.GreaterThanOrEqual, new NumberValue(4)));

        var keys = await NewEngine().ExecuteAsync(def);
        Assert.Single(keys);
    }

    [Fact]
    public async Task Or_combines_rules()
    {
        SeedTrack("Rock", genres: ["Rock"]);
        SeedTrack("Punk", genres: ["Punk"]);
        SeedTrack("Jazz", genres: ["Jazz"]);

        var def = new SmartPlaylistDefinition(
            new RuleGroup(LogicalOperator.Or,
            [
                Rule(TrackProperty.Genre, FilterOperator.Equals, new TextValue("Rock")),
                Rule(TrackProperty.Genre, FilterOperator.Equals, new TextValue("Punk"))
            ]),
            [],
            null);

        Assert.Equal(2, await NewEngine().CountAsync(def));
    }

    [Fact]
    public async Task TrackName_contains_is_case_insensitive_like()
    {
        SeedTrack("Paranoid Android");
        SeedTrack("Karma Police");

        var def = Where(Rule(TrackProperty.TrackName, FilterOperator.Contains, new TextValue("paranoid")));

        Assert.Equal(1, await NewEngine().CountAsync(def));
    }

    [Fact]
    public async Task Sort_orders_by_rating_desc_then_name()
    {
        SeedTrack("B", rating: 5);
        SeedTrack("A", rating: 5);
        SeedTrack("C", rating: 3);

        var def = new SmartPlaylistDefinition(
            RuleGroup.Empty(),
            [new SortDefinition(TrackProperty.Rating, true), new SortDefinition(TrackProperty.TrackName, false)],
            null);

        var rows = await NewEngine().PreviewAsync(def, 10);
        Assert.Equal(["A", "B", "C"], rows.Select(r => r.Name));
    }

    [Fact]
    public async Task MaxTracks_limits_results_but_count_reports_total()
    {
        for (var i = 0; i < 5; i++)
        {
            SeedTrack($"Track {i}", rating: 5);
        }

        var def = new SmartPlaylistDefinition(
            new RuleGroup(LogicalOperator.And,
                [Rule(TrackProperty.Rating, FilterOperator.GreaterThanOrEqual, new NumberValue(1))]),
            [],
            2);

        var engine = NewEngine();
        Assert.Equal(5, await engine.CountAsync(def));
        Assert.Equal(2, (await engine.ExecuteAsync(def)).Count);
    }

    [Fact]
    public async Task MaxTracks_without_a_user_sort_returns_a_deterministic_subset()
    {
        // Identical facets and no user sort: the cap must still pick the same rows every run (PK
        // tiebreaker) rather than an arbitrary subset that differs from execution to execution.
        for (var i = 0; i < 6; i++)
        {
            SeedTrack("Same", rating: 5);
        }

        var def = new SmartPlaylistDefinition(
            new RuleGroup(LogicalOperator.And,
                [Rule(TrackProperty.Rating, FilterOperator.GreaterThanOrEqual, new NumberValue(1))]),
            [],
            3);

        var engine = NewEngine();
        var first = (await engine.ExecuteAsync(def)).Select(k => k.TrackId).ToList();
        var second = (await engine.ExecuteAsync(def)).Select(k => k.TrackId).ToList();

        Assert.Equal(3, first.Count);
        Assert.Equal(first, second);
    }

    [Fact]
    public async Task Empty_definition_matches_everything()
    {
        SeedTrack("One");
        SeedTrack("Two");

        var def = new SmartPlaylistDefinition(RuleGroup.Empty(), [], null);

        Assert.Equal(2, await NewEngine().CountAsync(def));
    }

    [Fact]
    public async Task Execute_returns_resolvable_keys_with_display_facets()
    {
        var id = SeedTrack("One", "Album X", "Artist Y", TimeSpan.FromMinutes(4));

        var rows = await NewEngine().ExecuteAsync(new SmartPlaylistDefinition(RuleGroup.Empty(), [], null));

        var row = Assert.Single(rows);
        Assert.Equal(Source, row.SourceId);
        Assert.Equal(id.ToString(), row.TrackId);
        // The denormalised display facts come back on the row, so a smart playlist renders without
        // re-resolving against the owning plugin.
        Assert.Equal("One", row.Name);
        Assert.Equal("Album X", row.AlbumName);
        Assert.Equal("Artist Y", row.ArtistName);
        Assert.Equal(TimeSpan.FromMinutes(4).Ticks, row.DurationTicks);
    }

    // ── Materialization ceiling ──────────────────────────────────────────────────

    [Fact]
    public void ResolveLimit_UncappedDefinition_FallsBackToCeiling()
    {
        // No MaxTracks: the result is still bounded so a broad definition can't materialize the whole library.
        Assert.Equal(10_000, SmartPlaylistEngine.ResolveLimit(null));
    }

    [Fact]
    public void ResolveLimit_MaxTracksBelowCeiling_IsHonoured()
    {
        Assert.Equal(50, SmartPlaylistEngine.ResolveLimit(50));
    }

    [Fact]
    public void ResolveLimit_MaxTracksAboveCeiling_IsClampedToCeiling()
    {
        Assert.Equal(10_000, SmartPlaylistEngine.ResolveLimit(1_000_000));
    }
}