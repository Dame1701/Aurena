// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Extensibility;
using Aurena.UI.Common;

namespace Aurena.Tests.UI;

// The shared two-group facet co-refinement used by the retro grid and the global search: each group lists the
// badges available under the other group's selection, with selected chips pinned so they stay de-selectable.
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
    public void Selecting_a_machine_narrows_the_formats_to_only_that_machines_formats()
    {
        var groups = Refined(Items);

        // Selecting the C64 leaves only its SID — the AY that belongs to the other machines is no longer offered.
        groups.All.Single(facet => facet.Badge.Key == "c64").ToggleCommand.Execute(null);

        Assert.Equal(["sid"], groups.Formats.Select(facet => facet.Badge.Key));
    }

    [Fact]
    public void Selecting_a_format_narrows_the_machines_to_only_those_carrying_it()
    {
        var groups = Refined(Items);

        // Selecting AY leaves only the machines that have an AY tune — the C64 (SID-only) drops out.
        groups.All.Single(facet => facet.Badge.Key == "ay").ToggleCommand.Execute(null);

        Assert.Equal(["amstrad", "spectrum"], groups.Machines.Select(facet => facet.Badge.Key));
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

    // Wires RefineFrom's onToggled back to itself, exactly as the view-models do, so toggling a chip re-refines.
    private static BadgeFacetGroups Refined(IReadOnlyList<IReadOnlyList<MediaBadge>> items)
    {
        var groups = new BadgeFacetGroups();
        void Refine() => groups.RefineFrom(items, Refine);
        Refine();
        return groups;
    }

    private static MediaBadge Format(string key)
        => new() { Key = key, Label = key.ToUpperInvariant(), Category = BadgeCategory.FileFormat };

    private static MediaBadge Machine(string key)
        => new() { Key = key, Label = key.ToUpperInvariant(), Category = BadgeCategory.Platform };
}
