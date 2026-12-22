// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Extensibility;
using Aurena.UI.Common;

namespace Aurena.Tests.UI;

// The shared two-group facet co-refinement used by the retro grid and the global search: each group always
// lists every badge of its category, and marks the ones the other group's selection excludes as unavailable
// (the strip dims those in place rather than removing them, so the layout stays put). Selected chips stay
// interactive so they can be toggled back off.
public sealed class BadgeFacetGroupsTests
{
    // item = a collection's / track's badge set (its machines + formats).
    private static readonly IReadOnlyList<IReadOnlyList<MediaBadge>> Items =
    [
        [Machine("c64"), Format("sid")],
        [Machine("spectrum"), Format("ay")],
        [Machine("amstrad"), Format("ay")]
    ];

    [Fact]
    public void With_nothing_selected_each_group_lists_every_badge_of_its_category()
    {
        var groups = Refined(Items);

        Assert.Equal(["ay", "sid"], groups.Formats.Select(facet => facet.Badge.Key));
        Assert.Equal(["amstrad", "c64", "spectrum"], groups.Machines.Select(facet => facet.Badge.Key));
    }

    [Fact]
    public void Selecting_a_machine_dims_the_other_formats_but_keeps_them_listed()
    {
        var groups = Refined(Items);

        // Selecting the C64 keeps every format chip on screen, but only its SID stays available — the AY that
        // belongs to the other machines is dimmed (unavailable), not removed.
        groups.All.Single(facet => facet.Badge.Key == "c64").ToggleCommand.Execute(null);

        Assert.Equal(["ay", "sid"], groups.Formats.Select(facet => facet.Badge.Key));
        Assert.True(groups.Formats.Single(facet => facet.Badge.Key == "sid").IsAvailable);
        Assert.False(groups.Formats.Single(facet => facet.Badge.Key == "ay").IsAvailable);
    }

    [Fact]
    public void Selecting_a_format_dims_the_machines_that_do_not_carry_it()
    {
        var groups = Refined(Items);

        // Selecting AY keeps all machines listed; only those with an AY tune stay available — the C64 (SID-only)
        // is dimmed rather than dropped.
        groups.All.Single(facet => facet.Badge.Key == "ay").ToggleCommand.Execute(null);

        Assert.Equal(["amstrad", "c64", "spectrum"], groups.Machines.Select(facet => facet.Badge.Key));
        Assert.True(groups.Machines.Single(facet => facet.Badge.Key == "spectrum").IsAvailable);
        Assert.True(groups.Machines.Single(facet => facet.Badge.Key == "amstrad").IsAvailable);
        Assert.False(groups.Machines.Single(facet => facet.Badge.Key == "c64").IsAvailable);
    }

    [Fact]
    public void Refining_updates_availability_on_the_same_chip_instances_so_they_can_animate()
    {
        // The dim must fade, which means the existing chip control's Opacity has to change — so a re-refine must
        // update availability on the SAME BadgeFacetViewModel instances, not tear them down and rebuild (which
        // would snap). Guards that property: the AY chip object survives the toggle and just flips availability.
        var groups = Refined(Items);
        var ayBefore = groups.Formats.Single(facet => facet.Badge.Key == "ay");

        groups.All.Single(facet => facet.Badge.Key == "c64").ToggleCommand.Execute(null);

        var ayAfter = groups.Formats.Single(facet => facet.Badge.Key == "ay");
        Assert.Same(ayBefore, ayAfter);
        Assert.False(ayAfter.IsAvailable);
    }

    [Fact]
    public void A_selected_chip_is_never_dimmed_even_when_the_other_axis_excludes_it()
    {
        var groups = Refined(Items);

        // Select the C64 (a machine), then SID (a format only the C64 has) — consistent so far. Now also select
        // the Spectrum: it carries no SID, so it's unavailable, yet being selected it must stay full-strength.
        groups.All.Single(facet => facet.Badge.Key == "c64").ToggleCommand.Execute(null);
        groups.All.Single(facet => facet.Badge.Key == "sid").ToggleCommand.Execute(null);
        groups.All.Single(facet => facet.Badge.Key == "spectrum").ToggleCommand.Execute(null);

        var spectrum = groups.Machines.Single(facet => facet.Badge.Key == "spectrum");
        Assert.False(spectrum.IsAvailable);
        Assert.True(spectrum.IsInteractive);
        Assert.Equal(1.0, spectrum.ChipOpacity);
    }

    [Fact]
    public void A_selected_chip_is_pinned_so_it_stays_visible_even_when_the_other_axis_excludes_it()
    {
        IReadOnlyList<IReadOnlyList<MediaBadge>> items =
        [
            [Machine("c64"), Format("sid")],
            [Machine("spectrum"), Format("ay")]
        ];
        var groups = Refined(items);

        // Select both machines (OR within the machine axis), then a format only the C64 carries.
        groups.All.Single(facet => facet.Badge.Key == "c64").ToggleCommand.Execute(null);
        groups.All.Single(facet => facet.Badge.Key == "spectrum").ToggleCommand.Execute(null);
        groups.All.Single(facet => facet.Badge.Key == "sid").ToggleCommand.Execute(null);

        // The Spectrum has no SID tune, yet it must stay in the strip (selected) so it can be toggled back off.
        var spectrum = groups.Machines.Single(facet => facet.Badge.Key == "spectrum");
        Assert.True(spectrum.IsSelected);
    }

    [Fact]
    public void ClearSelection_deselects_every_chip_in_both_groups()
    {
        var groups = Refined(Items);
        groups.All.Single(facet => facet.Badge.Key == "c64").ToggleCommand.Execute(null);
        groups.All.Single(facet => facet.Badge.Key == "ay").ToggleCommand.Execute(null);
        Assert.NotEmpty(groups.Selected);

        groups.ClearSelection();

        Assert.Empty(groups.Selected);
        Assert.All(groups.All, facet => Assert.False(facet.IsSelected));
    }

    // Wires RefineFrom's onToggled back to itself, exactly as the view-models do, so toggling a chip re-refines.
    private static BadgeFacetGroups Refined(IReadOnlyList<IReadOnlyList<MediaBadge>> items)
    {
        var groups = new BadgeFacetGroups();

        void Refine()
        {
            groups.RefineFrom(items, Refine);
        }

        Refine();
        return groups;
    }

    private static MediaBadge Format(string key)
        => new()
        {
            Key = key,
            Label = key.ToUpperInvariant(),
            Category = BadgeCategory.FileFormat
        };

    private static MediaBadge Machine(string key)
        => new()
        {
            Key = key,
            Label = key.ToUpperInvariant(),
            Category = BadgeCategory.Platform
        };
}