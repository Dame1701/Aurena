// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.UI.Icons;

namespace Aurena.UI;

/// <summary>
///     A collection handed to an action that is about to act on it, plus the two things a
///     <see cref="TrackCollection" /> cannot say about itself.
/// </summary>
/// <param name="Collection">
///     Hydrated with its tracks — a grid holds track-less summaries, so whoever raises the menu loads the
///     full collection before executing rather than every action having to know how.
/// </param>
/// <param name="Attribution">
///     Who the collection belongs to: an album's artist, a podcast's publisher. Null for a playlist, which has
///     nobody to credit.
/// </param>
/// <param name="ItemNoun">Singular noun for the collection's members — "track", "episode".</param>
/// <param name="SelectedTrackIds">
///     The rows the user had selected when they raised the menu, or empty for "no selection". An action that
///     works on a subset narrows itself to these; <b>empty means the whole collection</b>, which is what keeps a
///     list that has no selection concept — and every action that ignores selection — working unchanged.
///     <para>
///         Ids rather than tracks because a track list holds row view-models, not <c>ITrack</c>s, and because
///         resolving them against the collection is what puts the subset back into collection order: a
///         ctrl-click selection arrives in click order, and export names its scratch files by position.
///     </para>
/// </param>
public sealed record CollectionContextInfo(
    TrackCollection Collection,
    string? Attribution = null,
    string ItemNoun = "track",
    IReadOnlyCollection<TrackId>? SelectedTrackIds = null);

/// <summary>
///     The collection-level sibling of <see cref="ITrackContextAction" /> (docs/workflow-engine-plan.md §17.6):
///     how one plugin contributes an entry to another's collection context menu without either referencing the
///     other. AudioTransformation contributes "Export…"; the collection plugins render whatever is contributed
///     and name export nowhere.
///     <para>
///         <b>Empty is a valid answer.</b> No contributor means no entry — which is what makes "no DLL, no
///         menu item" fall out of the mechanism instead of being coded into each collection plugin.
///     </para>
/// </summary>
public interface ICollectionContextAction
{
    string Label { get; }

    IconDescriptor? IconKind { get; }

    /// <summary>
    ///     Whether this action applies. Called to draw the menu, so it must be cheap and must cope with a
    ///     <b>track-less</b> collection: a grid of a thousand albums cannot load each one's tracks to decide
    ///     whether to show a menu item.
    /// </summary>
    bool CanExecute(TrackCollection collection);

    /// <summary>Runs the action against the hydrated collection.</summary>
    Task ExecuteAsync(CollectionContextInfo collection);
}