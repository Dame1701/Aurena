// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive.Linq;
using System.Windows.Input;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.UI;
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;
using Playlists.Plugin.Data.Models;
using Playlists.Plugin.Events;
using Playlists.Plugin.Services;
using ReactiveUI;

namespace Playlists.Plugin.Shared;

public class PlaylistViewModel : ViewModelBase
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly ISmartPlaylistRefresher _refresher;

    // Resolves this playlist's path-less rows to real, path-bearing tracks when an export runs. Null when no
    // plugin contributes a collection action (AudioTransformation absent), in which case there is no menu to
    // build and nothing to resolve for — "no DLL, no menu entry", exactly as albums and retro behave.
    private readonly Func<TrackCollectionSnapshot, Task<IReadOnlyList<ITrack>>>? _resolveRows;

    private PlaylistSnapshot _snapshot;

    // The ctor takes the public TrackCollectionSnapshot base so the public factory signature never mentions
    // the internal PlaylistSnapshot; a playlist grid/editor item is always a PlaylistSnapshot, so downcast.
    public PlaylistViewModel(
        IMemoryMessageBus messageBus,
        ISmartPlaylistRefresher refresher,
        TrackCollectionSnapshot playlist,
        IReadOnlyList<ICollectionContextAction>? collectionActions = null,
        Func<TrackCollectionSnapshot, Task<IReadOnlyList<ITrack>>>? resolveRows = null)
    {
        _messageBus = messageBus;
        _refresher = refresher;
        _resolveRows = resolveRows;

        _snapshot = (PlaylistSnapshot)playlist;

        // Whatever another plugin contributes to a collection's menu — one "Export…" entry when
        // AudioTransformation is present, nothing when it is not, so the entry is absent without this plugin
        // ever naming export. Built from the current snapshot; the action re-resolves the playlist when run.
        ContextActions = resolveRows is null
            ? []
            :
            [
                .. (collectionActions ?? [])
                .Where(a => a.CanExecute(_snapshot))
                .Select(a => CollectionContextActionViewModel.For(a, HydrateForExportAsync))
            ];

        PlaylistSelectedCommand = ReactiveCommand.CreateFromTask(PlaylistSelectedAsync);

        // An imported playlist owns a Delete entry (it links external files rather than being edited in the
        // editor like a library playlist). The command confirms with the user first (via the view-supplied
        // ConfirmDelete) and then removes only the database rows — the linked files are left in place, so it
        // carries no file I/O.
        DeleteCommand = ReactiveCommand.CreateFromTask(DeleteAsync);

        // Opens the folder that holds the imported .m3u8 in the OS file browser — the playlist equivalent of
        // the "Locate in file system" action albums and retro collections offer.
        RevealLocationCommand = ReactiveCommand.Create(RevealLocation);

        // Built-in (system-generated) playlists are re-seeded on every launch, so renaming one doesn't
        // stick — block the double-click rename for them. Delete is gated the same way in the editor.
        var canRename = this.WhenAnyValue(x => x.IsBuiltIn).Select(b => !b);
        BeginRenameCommand = ReactiveCommand.Create(BeginRename, canRename);
        CommitRenameCommand = ReactiveCommand.Create(CommitRename);
        CancelRenameCommand = ReactiveCommand.Create(CancelRename);
    }

    // The immutable snapshot this item renders. Replaced wholesale (never mutated) when a refresh or an
    // update event delivers a new one. Internal: the mutable entity never reaches a view, and XAML binds
    // the derived display properties below, not this.
    internal PlaylistSnapshot Snapshot
    {
        get => _snapshot;
        set
        {
            _snapshot = value;
            this.RaisePropertyChanged(nameof(Name));
            this.RaisePropertyChanged(nameof(IsSmart));
            this.RaisePropertyChanged(nameof(IsBuiltIn));
            this.RaisePropertyChanged(nameof(IsImported));
            this.RaisePropertyChanged(nameof(LinkedToPath));
            this.RaisePropertyChanged(nameof(CanEditDefinition));
            this.RaisePropertyChanged(nameof(CanDelete));
            this.RaisePropertyChanged(nameof(TypeIcon));
            this.RaisePropertyChanged(nameof(ShowMenuButton));
        }
    }

    /// <summary>
    ///     Contributed menu entries for this playlist — "Export…" when AudioTransformation is present, empty
    ///     otherwise. The same list the grid tile and the detail header both bind to, so both surfaces show an
    ///     identical menu.
    /// </summary>
    public IReadOnlyList<CollectionContextActionViewModel> ContextActions { get; }

    /// <summary>Drives the menu button's visibility — no contributed actions, no button.</summary>
    public bool HasContextActions => ContextActions.Count > 0;

    // Whether this playlist can be deleted from its context menu — every user-created playlist (manual,
    // smart, imported) can; the system-generated built-ins (Recently Added, …) cannot, as they are re-seeded
    // each launch. Mirrors the editor's RemovePlaylistCommand gate.
    public bool CanDelete => !Snapshot.IsBuiltIn;

    /// <summary>
    ///     Whether the context-menu button shows at all: whenever there is something to put in it — a
    ///     contributed action, or the playlist's own Delete entry.
    /// </summary>
    public bool ShowMenuButton => HasContextActions || CanDelete;

    public ICommand PlaylistSelectedCommand { get; }

    public ICommand DeleteCommand { get; }

    // Confirms the delete with the user before it runs. Supplied by the view, which owns the dialog, the
    // parent window, and the imported-vs-library copy. Null until a view binds it — with none bound (e.g. a
    // headless execution) the command deletes directly, matching AlbumGridItemViewModel.ConfirmDeleteAlbum.
    public Func<Task<bool>>? ConfirmDelete { get; set; }

    public ICommand RevealLocationCommand { get; }

    public ICommand BeginRenameCommand { get; }

    public ICommand CommitRenameCommand { get; }

    public ICommand CancelRenameCommand { get; }

    public bool IsRenaming
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string EditingName
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string Name => Snapshot.Name;

    public bool IsSmart => Snapshot.IsSmart;

    public bool IsBuiltIn => Snapshot.IsBuiltIn;

    // True for a playlist that links external files imported from an .m3u8, rather than one backed by the
    // library. Drives the imported pill and the context-menu Delete.
    public bool IsImported => Snapshot.IsImported;

    // The physical location this playlist is linked to (the imported .m3u8), shown in accent on the linked
    // overlay's tooltip after a "Linked to: " prefix. Empty for a library playlist.
    public string LinkedToPath => Snapshot.ImportedFromPath ?? string.Empty;

    // Only user-defined smart playlists can have their query edited; built-ins are read-only.
    public bool CanEditDefinition => Snapshot.IsSmart && !Snapshot.IsBuiltIn;

    // The list glyph that distinguishes manual / user-smart / built-in playlists at a glance. An imported
    // playlist keeps the ordinary playlist glyph and is instead marked by the small "linked" overlay on its
    // artwork (see LinkedOverlayIcon / the views), so the corner badge isn't redundant with the big glyph.
    public IconDescriptor TypeIcon => Snapshot switch
    {
        { IsBuiltIn: true } => PackIconPhosphorIconsKind.Star,
        { IsSmart: true } => PackIconPhosphorIconsKind.GearSix,
        _ => PackIconPhosphorIconsKind.Playlist
    };

    // The glyph overlaid on the artwork corner to mark an imported (linked) playlist. Bound by the tile and
    // the detail header; only shown when IsImported.
    public IconDescriptor LinkedOverlayIcon => PackIconPhosphorIconsKind.LinkSimple;

    private async Task PlaylistSelectedAsync()
    {
        // Re-run a smart playlist's query before opening so it reflects the current library (new tracks,
        // changed play counts, rolled-forward relative dates), adopting the fresh snapshot; a no-op for
        // manual playlists. Awaited so the open lands on the fresh set.
        Snapshot = (PlaylistSnapshot)await _refresher.RefreshAsync(Snapshot);

        // One orchestrated navigation: the host loads the playlist into the detail view and switches
        // the view in sequence, so the tracks view never briefly shows the previously-opened playlist.
        _messageBus.PublishLatest(new OpenCollectionEvent(Snapshot));
    }

    // Loads the full collection for a contributed export action. A playlist row is path-less — its FilePath is
    // resolved lazily at playback (PlaylistRowTrack) — so the rows are resolved back to their real,
    // path-bearing tracks first, letting the shared export pipeline treat a playlist like any other
    // collection. The snapshot already carries the rows, so nothing is loaded from the repository; the CURRENT
    // snapshot is read, so a refreshed smart playlist exports its latest contents. Whole-playlist by design —
    // no selection subset, because exporting a playlist means exporting all of it.
    private async Task<CollectionContextInfo?> HydrateForExportAsync()
    {
        if (_resolveRows is null)
        {
            return null;
        }

        var tracks = await _resolveRows(Snapshot);
        var collection = new TrackCollection
        {
            CollectionId = Snapshot.CollectionId,
            Name = Snapshot.Name,
            OrderedTracks = tracks.ToList()
        };

        // A playlist credits nobody (null attribution), and its members are plain "track"s — both the export
        // dialog's defaults.
        return new CollectionContextInfo(collection);
    }

    private void BeginRename()
    {
        EditingName = Snapshot.Name;
        IsRenaming = true;
    }

    private void CommitRename()
    {
        if (IsRenaming && !string.IsNullOrWhiteSpace(EditingName))
        {
            _messageBus.Publish(new SavePlaylistEvent(Snapshot.ToWrite(EditingName)));
        }

        IsRenaming = false;
    }

    private void CancelRename()
    {
        IsRenaming = false;
    }

    // Removes the imported playlist after confirming with the user. A bound ConfirmDelete that returns false
    // aborts; with none bound the delete proceeds. The repository cascade-deletes its rows; nothing touches
    // the linked files on disk, so the external audio the playlist pointed at is left exactly where it was.
    private async Task DeleteAsync()
    {
        if (ConfirmDelete is not null && !await ConfirmDelete())
        {
            return;
        }

        _messageBus.Publish(new RemovePlaylistEvent(Snapshot.Id));
    }

    // Opens the folder containing the imported .m3u8. A no-op if the path is gone (the folder was moved or
    // the drive unmounted) — locating a file that isn't there has nothing to show.
    private void RevealLocation()
    {
        if (Snapshot.ImportedFromPath is { } path && Path.GetDirectoryName(path) is { Length: > 0 } folder)
        {
            FileUtilities.OpenFolder(folder);
        }
    }
}