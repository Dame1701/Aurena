// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Windows.Input;
using Aurena.UI.Common;
using Aurena.UI.Icons;
using ReactiveUI;

namespace Aurena.UI;

/// <summary>
///     One contributed <see cref="ICollectionContextAction" /> rendered as a menu entry — the shared view-model
///     a collection grid binds its context menu to. It carries only what a menu shows (a label, an optional
///     icon, a command); the command hydrates the collection on demand before running the action, because a
///     grid holds track-less summaries (docs/workflow-engine-plan.md §17.6).
/// </summary>
public sealed class CollectionContextActionViewModel : ReactiveObject
{
    private CollectionContextActionViewModel(string label, IconDescriptor? iconKind, ICommand command)
    {
        Label = label;
        IconKind = iconKind;
        Command = command;
    }

    public string Label { get; }

    public IconDescriptor? IconKind { get; }

    public ICommand Command { get; }

    /// <param name="hydrateAsync">
    ///     Loads the full collection for the action, because the grid holds a track-less summary and a
    ///     contributor handed that would find nothing to work with. Deferred into the command rather than done
    ///     to draw the menu, so a grid of many collections does not load every one. Null means the collection
    ///     has gone since the menu opened, and the action simply does not run.
    /// </param>
    public static CollectionContextActionViewModel For(
        ICollectionContextAction action, Func<Task<CollectionContextInfo?>> hydrateAsync) =>
        new(action.Label, action.IconKind, CommandFor(action, hydrateAsync));

    /// <summary>
    ///     The command a contributed collection action runs behind, shared by every collection's menu
    ///     view-model (album, retro, playlist) so all three behave identically: hydrate the collection —
    ///     showing a brief spinner if that resolve is slow, as a large playlist's row-by-source resolution can
    ///     be — then run the action against it. A null hydrate result means the collection has gone since the
    ///     menu opened, and the action simply does not run.
    /// </summary>
    public static ICommand CommandFor(
        ICollectionContextAction action, Func<Task<CollectionContextInfo?>> hydrateAsync) =>
        ReactiveCommand.CreateFromTask(async () =>
        {
            var context = await BusyDialog.RunAsync($"Preparing {BusyLabel(action.Label)}…", hydrateAsync);
            if (context is not null)
            {
                await action.ExecuteAsync(context);
            }
        });

    // "Export…" → "export": the busy message reads "Preparing export…" without the action label's trailing
    // ellipsis or capitalisation.
    private static string BusyLabel(string label)
    {
        var trimmed = label.TrimEnd('.', '…', ' ');
        return trimmed.Length == 0 ? "export" : char.ToLowerInvariant(trimmed[0]) + trimmed[1..];
    }
}