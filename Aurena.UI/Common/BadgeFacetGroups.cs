// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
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
    ///     Re-refines both groups over <paramref name="items" /> — each item's badges (a collection's
    ///     machines+formats, or a track's format+machine). Each group always lists <em>every</em> badge of its
    ///     category present across the items; picking a chip in one axis then marks the other axis's chips that
    ///     no matching item carries as <see cref="BadgeFacetViewModel.IsAvailable" />=false, so the strip dims
    ///     them in place rather than removing them (a stable layout — the removed-chip reflow is what made the
    ///     groups shift around). A selected chip is never treated as unavailable, so it stays de-selectable even
    ///     when the other axis would exclude it (the OR-within-axis case). Selection carry-over and the in-place
    ///     availability refresh are as <see cref="Rebuild" />. Returns true when either group has chips.
    /// </summary>
    public bool RefineFrom(IReadOnlyList<IReadOnlyList<MediaBadge>> items, Action onToggled)
    {
        var formats = AllOfCategory(items, BadgeCategory.FileFormat);
        var machines = AllOfCategory(items, BadgeCategory.Platform);
        var availableFormats = AvailableKeys(items, AxisFilter(Machines), BadgeCategory.FileFormat);
        var availableMachines = AvailableKeys(items, AxisFilter(Formats), BadgeCategory.Platform);
        return Rebuild(formats, availableFormats, machines, availableMachines, onToggled);
    }

    // Every distinct badge of a category present across the items, ordered by label — the full chip set a group
    // always shows (availability then dims the ones the other axis excludes, rather than removing them).
    private static List<MediaBadge> AllOfCategory(
        IReadOnlyList<IReadOnlyList<MediaBadge>> items, BadgeCategory category)
        => items
            .SelectMany(badges => badges)
            .Where(badge => badge.Category == category)
            .DistinctBy(badge => badge.Key)
            .OrderBy(badge => badge.Label, StringComparer.OrdinalIgnoreCase)
            .ToList();

    // The keys of a category carried by the items that satisfy the other axis's selection — the chips that stay
    // available (undimmed). With nothing selected on the other axis every badge of the category is available.
    private static HashSet<string> AvailableKeys(
        IReadOnlyList<IReadOnlyList<MediaBadge>> items, BadgeFilter otherAxis, BadgeCategory category)
        => items
            .Where(otherAxis.Matches)
            .SelectMany(badges => badges)
            .Where(badge => badge.Category == category)
            .Select(badge => badge.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    // The current selection on one group as a filter (empty when none), used to narrow the other group.
    private static BadgeFilter AxisFilter(IEnumerable<BadgeFacetViewModel> facets)
    {
        var selected = facets.Where(facet => facet.IsSelected).Select(facet => facet.Badge).ToImmutableArray();
        return selected.IsEmpty
            ? BadgeFilter.Empty
            : new BadgeFilter
            {
                Selected = selected
            };
    }

    // Rebuilds both groups from the supplied ordered badge lists, carrying the current selection over by key (so
    // an in-flight selection survives). onToggled fires whenever any chip toggles. Returns true when either group
    // has chips.
    private bool Rebuild(
        IReadOnlyList<MediaBadge> formats, IReadOnlySet<string> availableFormats,
        IReadOnlyList<MediaBadge> machines, IReadOnlySet<string> availableMachines, Action onToggled)
    {
        var selectedKeys = All
            .Where(facet => facet.IsSelected)
            .Select(facet => facet.Badge.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        ReplaceOrRefresh(Formats, formats, availableFormats, selectedKeys, onToggled);
        ReplaceOrRefresh(Machines, machines, availableMachines, selectedKeys, onToggled);
        return Formats.Count > 0 || Machines.Count > 0;
    }

    public void Clear()
    {
        Formats.Clear();
        Machines.Clear();
    }

    // Deselects every chip in both groups, leaving them listed. The caller re-refines afterwards to lift the
    // dimming and re-broadcast the now-empty selection.
    public void ClearSelection()
    {
        foreach (var facet in All)
        {
            facet.IsSelected = false;
        }
    }

    // When the chip set is unchanged (the common case — the library's badges are stable, only the selection
    // moved), refresh availability on the existing chip instances so their controls fade the dim transition
    // rather than being torn down and recreated (which would snap). Only when the badge set itself changes (a
    // collection added/removed) are the chips rebuilt, carrying the selection over by key.
    private static void ReplaceOrRefresh(
        ObservableCollection<BadgeFacetViewModel> target, IReadOnlyList<MediaBadge> badges,
        IReadOnlySet<string> availableKeys, IReadOnlySet<string> selectedKeys, Action onToggled)
    {
        if (badges.Select(badge => badge.Key).SequenceEqual(target.Select(facet => facet.Badge.Key)))
        {
            foreach (var facet in target)
            {
                facet.IsAvailable = availableKeys.Contains(facet.Badge.Key);
            }

            return;
        }

        target.ReplaceWith(badges.Select(badge =>
            new BadgeFacetViewModel(badge, selectedKeys.Contains(badge.Key), onToggled)
            {
                IsAvailable = availableKeys.Contains(badge.Key)
            }));
    }
}