// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;
using Albums.Plugin.Albums;
using System.Windows.Input;
using Albums.Plugin.MediaScan;
using Aurena.Core.Models;
using Aurena.UI;
using ReactiveUI;

namespace Albums.Plugin.Tracks;

// The metadata editor's write surface: binds the save / write-tags / filename-sync / folder-sync
// commands to their commands and exposes the bound state the view needs (the concurrency Conflict gate
// and the folder-sync prompt). The commands hold the actual logic; this owns only the command wiring,
// the shared Conflict gate. Shares the editor's host and edit session.
// The view binds to it through Editor.Persistence.
internal sealed class AlbumPersistenceViewModel : ViewModelBase
{
    private readonly TrackEditSession _editSession;

    public AlbumPersistenceViewModel(
        IAlbumEditorHost host,
        TrackEditSession editSession,
        IAlbumEditStore albumEditStore,
        IEditorDialogs dialogs,
        AlbumSaveCommand saveCommand,
        WriteTagsCommand writeTagsCommand,
        SyncFilenamesCommand syncFilenamesCommand)
    {
        _editSession = editSession;

        Conflict = new AlbumSaveConflictGate(albumEditStore, dialogs);
        var editor = new EditorContext(host, editSession, Conflict);

        // CanSave already folds in the session lock (held while a scan runs), so a header edit that marks
        // the session dirty mid-scan won't re-enable saving.
        SaveCommand = ReactiveCommand.CreateFromTask(
            () => saveCommand.ExecuteAsync(editor), _editSession.WhenAnyValue(x => x.CanSave));
        // Disabled while the session is locked (a scan is running) alongside the other mutating edit
        // commands: a running fingerprint is about to overwrite the very sidecars/metadata these write.
        WriteTagsCommand = ReactiveCommand.CreateFromTask(
            () => writeTagsCommand.ExecuteAsync(editor),
            _editSession.WhenAnyValue(
                x => x.IsActive,
                x => x.HasPendingSidecarChanges,
                x => x.IsLocked,
                (active, pending, locked) => active && !pending && !locked));
        // Renames files to match the saved track metadata, so it must wait until pending edits are
        // committed — otherwise it would rename to the old names (or appear to do nothing).
        SyncFilenamesCommand = ReactiveCommand.CreateFromTask(
            () => syncFilenamesCommand.ExecuteAsync(editor),
            _editSession.WhenAnyValue(
                x => x.IsActive,
                x => x.HasUnsavedChanges,
                x => x.IsLocked,
                (active, unsaved, locked) => active && !unsaved && !locked));
        SyncFolderNameCommand = ReactiveCommand.Create(_editSession.RequestFolderSync);
        _editSession.WhenAnyValue(x => x.FolderSyncRequired).Subscribe(_ => this.RaisePropertyChanged(nameof(FolderSyncRequired)));
    }

    // The optimistic-concurrency guard shared by the save and write-tags commands; owns the pre-write
    // version check and the dismissable "changed elsewhere" notice. The view binds to it through
    // Editor.Persistence.Conflict.
    public AlbumSaveConflictGate Conflict { get; }

    public ICommand SaveCommand { get; }

    public ICommand WriteTagsCommand { get; }

    public ICommand SyncFilenamesCommand { get; }

    public ICommand SyncFolderNameCommand { get; }

    // True when the album's folder no longer matches its metadata, so the view offers a one-click sync.
    public bool FolderSyncRequired => _editSession.FolderSyncRequired;
}
