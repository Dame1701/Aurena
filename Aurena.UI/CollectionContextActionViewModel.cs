// --------------------------------------------------------------
//  Copyright (c) 2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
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
        new(action.Label, action.IconKind, ReactiveCommand.CreateFromTask(async () =>
        {
            if (await hydrateAsync() is { } context)
            {
                await action.ExecuteAsync(context);
            }
        }));
}
