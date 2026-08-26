// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using Aurena.Extensibility;
using Aurena.UI.Extensions;

namespace Aurena.UI.Common;

/// <summary>
///     The view-model side of a two-group badge filter strip — the format chips and the machine chips, shared
///     by the global search and the retro grid. Owns the two chip collections and the plumbing every such strip
///     needs: turning badges into chips, carrying the current selection over a rebuild by key, and skipping the
///     swap when a group is unchanged so the strip doesn't flicker. What badges each group should show — the
///     *policy* (query-scoped in search, whole-library with co-refinement in the grid) — stays with the
///     consumer, which hands the already-ordered badge lists to <see cref="Rebuild" />.
/// </summary>
public sealed class BadgeFacetGroups
{
    public ObservableCollection<BadgeFacetViewModel> Formats { get; } = [];
    public ObservableCollection<BadgeFacetViewModel> Machines { get; } = [];

    /// <summary>Both groups' chips in one sequence — for reading the combined selection.</summary>
    public IEnumerable<BadgeFacetViewModel> All => Formats.Concat(Machines);

    /// <summary>The badges the user has currently selected across both groups.</summary>
    public IEnumerable<MediaBadge> Selected => All.Where(facet => facet.IsSelected).Select(facet => facet.Badge);

    /// <summary>
    ///     Rebuilds both groups by co-refinement over <paramref name="items" /> — each item's badges (a
    ///     collection's machines+formats, or a track's format+machine). The format group shows the formats
    ///     carried by the items matching the current machine selection; the machine group the machines carried
    ///     by the items matching the current format selection — so picking one axis narrows the other. Each
    ///     group also pins its own currently-selected chips, so a selection stays visible and de-selectable even
    ///     when the other axis would otherwise exclude it (the OR-within-axis case: two machines selected, then
    ///     a format only one has — the other machine must remain toggle-off-able). Selection carry-over and the
    ///     flicker-free swap are as <see cref="Rebuild" />. Returns true when either group has chips.
    /// </summary>
    public bool RefineFrom(IReadOnlyList<IReadOnlyList<MediaBadge>> items, Action onToggled)
    {
        var formats = AvailablePinned(items, AxisFilter(Machines), BadgeCategory.FileFormat, Formats);
        var machines = AvailablePinned(items, AxisFilter(Formats), BadgeCategory.Platform, Machines);
        return Rebuild(formats, machines, onToggled);
    }

    // The badges of one category available under the other axis's selection (those carried by the items whose
    // badges satisfy otherAxis), unioned with this group's own selected badges (pinned), distinct by key and
    // ordered by label — the ordered list Rebuild consumes.
    private static List<MediaBadge> AvailablePinned(
        IReadOnlyList<IReadOnlyList<MediaBadge>> items, BadgeFilter otherAxis, BadgeCategory category,
        IEnumerable<BadgeFacetViewModel> currentGroup)
        => items
            .Where(otherAxis.Matches)
            .SelectMany(badges => badges)
            .Where(badge => badge.Category == category)
            .Concat(currentGroup.Where(facet => facet.IsSelected).Select(facet => facet.Badge))
            .DistinctBy(badge => badge.Key)
            .OrderBy(badge => badge.Label, StringComparer.OrdinalIgnoreCase)
            .ToList();

    // The current selection on one group as a filter (empty when none), used to narrow the other group.
    private static BadgeFilter AxisFilter(IEnumerable<BadgeFacetViewModel> facets)
    {
        var selected = facets.Where(facet => facet.IsSelected).Select(facet => facet.Badge).ToImmutableArray();
        return selected.IsEmpty ? BadgeFilter.Empty : new BadgeFilter { Selected = selected };
    }

    // Rebuilds both groups from the supplied ordered badge lists, carrying the current selection over by key (so
    // an in-flight selection survives) and leaving a group untouched when its badges are unchanged (no flicker).
    // onToggled fires whenever any chip toggles. Returns true when either group has chips.
    private bool Rebuild(
        IReadOnlyList<MediaBadge> formats, IReadOnlyList<MediaBadge> machines, Action onToggled)
    {
        var selectedKeys = All
            .Where(facet => facet.IsSelected)
            .Select(facet => facet.Badge.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        ReplaceIfChanged(Formats, formats, selectedKeys, onToggled);
        ReplaceIfChanged(Machines, machines, selectedKeys, onToggled);
        return Formats.Count > 0 || Machines.Count > 0;
    }

    public void Clear()
    {
        Formats.Clear();
        Machines.Clear();
    }

    private static void ReplaceIfChanged(
        ObservableCollection<BadgeFacetViewModel> target, IReadOnlyList<MediaBadge> badges,
        IReadOnlySet<string> selectedKeys, Action onToggled)
    {
        if (badges.Select(badge => badge.Key).SequenceEqual(target.Select(facet => facet.Badge.Key)))
        {
            return;
        }

        target.ReplaceWith(badges.Select(badge =>
            new BadgeFacetViewModel(badge, selectedKeys.Contains(badge.Key), onToggled)));
    }
}
