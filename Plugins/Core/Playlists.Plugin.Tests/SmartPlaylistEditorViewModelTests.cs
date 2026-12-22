// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Testing;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Playlists.Plugin.SmartPlaylists;

namespace Playlists.Plugin.Tests;

public sealed class SmartPlaylistEditorViewModelTests
{
    private static SmartPlaylistEditorViewModel NewEditor()
    {
        var catalog = new TrackPropertyCatalog();
        return new SmartPlaylistEditorViewModel(
            catalog,
            TestData.Engine(),
            new SmartPlaylistValidator(catalog),
            new ImmediateDispatcher(),
            NullLogger<SmartPlaylistEditorViewModel>.Instance);
    }

    [Fact]
    public async Task New_editor_starts_with_one_rule()
    {
        var editor = NewEditor();

        await editor.InitialiseAsync("New", null);

        Assert.Single(editor.Rules);
    }

    [Fact]
    public async Task Existing_definition_round_trips_through_the_editor()
    {
        var definition = new SmartPlaylistDefinition(
            new RuleGroup(LogicalOperator.Or,
            [
                new Rule(TrackProperty.Genre, FilterOperator.Equals, new TextValue("Rock")),
                new Rule(TrackProperty.Rating, FilterOperator.GreaterThanOrEqual, new NumberValue(4))
            ]),
            [new SortDefinition(TrackProperty.PlayCount, true)],
            100);

        var editor = NewEditor();
        await editor.InitialiseAsync("Faves", definition);

        Assert.Equal("Faves", editor.Name);
        Assert.Equal(2, editor.Rules.Count);
        Assert.Single(editor.Sorts);

        var rebuilt = SmartPlaylistSerializer.Deserialize(editor.BuildDefinitionJson());
        Assert.NotNull(rebuilt);
        Assert.Equal(LogicalOperator.Or, rebuilt!.Root.Operator);
        Assert.Equal(100, rebuilt.MaxTracks);
        Assert.Equal(2, rebuilt.Root.Children.OfType<Rule>().Count());
    }

    [Fact]
    public void Sort_direction_buttons_are_mutually_exclusive_mirrors()
    {
        var catalog = new TrackPropertyCatalog();
        var row = new SortRowViewModel(catalog.Properties, _ => { });

        // Default is descending.
        Assert.True(row.Descending);
        Assert.False(row.Ascending);

        // Choosing ascending flips descending off, and vice versa.
        row.Ascending = true;
        Assert.False(row.Descending);
        Assert.True(row.Ascending);

        row.Descending = true;
        Assert.False(row.Ascending);
        Assert.True(row.ToSort().Descending);
    }

    [Fact]
    public async Task Match_mode_maps_to_logical_operator()
    {
        var editor = NewEditor();
        await editor.InitialiseAsync("New", null);

        editor.MatchModeIndex = 1;

        var definition = SmartPlaylistSerializer.Deserialize(editor.BuildDefinitionJson());
        Assert.Equal(LogicalOperator.Or, definition!.Root.Operator);
    }

    private static class TestData
    {
        // A smart-playlist engine offering a fixed genre vocabulary and otherwise yielding no rows —
        // enough for the editor to build and validate rules without a real query backend.
        public static ISmartPlaylistEngine Engine()
        {
            var engine = Substitute.For<ISmartPlaylistEngine>();
            engine.GetGenresAsync().Returns(["Rock", "Metal", "Jazz"]);
            engine.ExecuteAsync(Arg.Any<SmartPlaylistDefinition>())
                .Returns([]);
            engine.PreviewAsync(Arg.Any<SmartPlaylistDefinition>(), Arg.Any<int>())
                .Returns([]);
            return engine;
        }
    }
}