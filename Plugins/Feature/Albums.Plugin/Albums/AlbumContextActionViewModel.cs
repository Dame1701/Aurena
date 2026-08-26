// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Windows.Input;
using Albums.Plugin.Data.Models;
using Albums.Plugin.Tracks;
using Aurena.UI;
using Aurena.UI.Icons;
using ReactiveUI;

namespace Albums.Plugin.Albums;

/// <summary>
///     One contributed entry in an album's context menu, from either extension point: this plugin's own
///     <see cref="IAlbumContextAction" /> (which speaks album), or the app-wide
///     <see cref="ICollectionContextAction" /> another plugin contributes (which speaks
///     <c>TrackCollection</c> and so knows nothing about albums). The menu renders them identically — which is
///     the point: nothing here names export, or any other contributor's feature.
/// </summary>
internal class AlbumContextActionViewModel : ReactiveObject
{
    private AlbumContextActionViewModel(string label, IconDescriptor? iconKind, int order, ICommand command)
    {
        Label = label;
        IconKind = iconKind;
        Order = order;
        Command = command;
    }

    public string Label { get; }

    public IconDescriptor? IconKind { get; }

    // Where this entry sits in the album menu, ascending — interleaved with the album's static items so the
    // whole menu sorts as one list (see AlbumContextMenuButton). A plugin's own IAlbumContextAction declares
    // its Order; an app-wide ICollectionContextAction (e.g. Export) has no album-specific order, so the album
    // assigns it a slot when building the view-model.
    public int Order { get; }

    public ICommand Command { get; }

    public static AlbumContextActionViewModel For(IAlbumContextAction action, AlbumContextInfo album) =>
        new(action.Label, action.IconKind, action.Order, ReactiveCommand.Create(() => action.Execute(album)));

    /// <param name="order">
    ///     The album-assigned slot for this app-wide collection action (it speaks TrackCollection, not album, so
    ///     it carries no album order of its own) — the album decides where collection-wide actions like Export sit.
    /// </param>
    /// <param name="hydrateAsync">
    ///     Loads the album with its tracks, because the grid holds track-less summaries and a contributor
    ///     handed one would find nothing to work with. Deferred to the command rather than done up front: a
    ///     grid of a thousand albums must not load every one of them just to draw a menu. Null means the album
    ///     has gone since the menu opened, and the action simply does not run.
    /// </param>
    public static AlbumContextActionViewModel For(
        ICollectionContextAction action, int order, Func<Task<CollectionContextInfo?>> hydrateAsync) =>
        // Shares the command with retro and playlist (via CollectionContextActionViewModel), so a contributed
        // action hydrates — behind the same "Preparing…" spinner when the resolve is slow — and runs
        // identically wherever it is shown.
        new(action.Label, action.IconKind, order,
            CollectionContextActionViewModel.CommandFor(action, hydrateAsync));
}