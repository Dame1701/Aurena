// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Album.Plugin.MediaScan;
using Aurena.Core.Models;
using Aurena.UI;
using ReactiveUI;

namespace Album.Plugin.Tracks;

// The metadata editor's write surface: binds the save / write-tags / filename-sync / folder-sync
// commands to their workflows and exposes the bound state the view needs (the concurrency Conflict gate
// and the folder-sync prompt). The workflows hold the actual logic; this owns only the command wiring,
// the shared Conflict gate, and the saved-state load shared with edit-mode entry. Shares the editor's
// host and edit session; the editor delegates into it one-directionally (LoadSavedStateAsync on entry).
// The view binds to it through Editor.Persistence.
internal sealed class AlbumPersistenceViewModel : ViewModelBase
{
    private readonly TrackEditSession _editSession;
    private readonly IAlbumEditorHost _host;
    private readonly AlbumSaveWorkflow _saveWorkflow;
    private readonly EditorStateLoader _stateLoader;
    private readonly SyncFilenamesWorkflow _syncFilenamesWorkflow;
    private readonly WriteTagsWorkflow _writeTagsWorkflow;

    public AlbumPersistenceViewModel(
        IAlbumEditorHost host,
        TrackEditSession editSession,
        ITrackIdentificationService trackIdentificationService,
        EditorStateLoader stateLoader,
        Func<IAlbumEditorHost, TrackEditSession, AlbumSaveConflictGate, AlbumSaveWorkflow> saveWorkflowFactory,
        Func<IAlbumEditorHost, TrackEditSession, AlbumSaveConflictGate, WriteTagsWorkflow> writeTagsWorkflowFactory,
        Func<IAlbumEditorHost, TrackEditSession, SyncFilenamesWorkflow> syncFilenamesWorkflowFactory)
    {
        _host = host;
        _editSession = editSession;
        _stateLoader = stateLoader;

        Conflict = new AlbumSaveConflictGate(trackIdentificationService);
        _saveWorkflow = saveWorkflowFactory(host, editSession, Conflict);
        _writeTagsWorkflow = writeTagsWorkflowFactory(host, editSession, Conflict);
        _syncFilenamesWorkflow = syncFilenamesWorkflowFactory(host, editSession);

        // CanSave already folds in the session lock (held while a scan runs), so a header edit that marks
        // the session dirty mid-scan won't re-enable saving.
        SaveCommand = ReactiveCommand.CreateFromTask(
            SaveAsync, _editSession.WhenAnyValue(x => x.CanSave));
        // Disabled while the session is locked (a scan is running) alongside the other mutating edit
        // commands: a running fingerprint is about to overwrite the very sidecars/metadata these write.
        WriteTagsCommand = ReactiveCommand.CreateFromTask(
            _writeTagsWorkflow.ExecuteAsync,
            _editSession.WhenAnyValue(
                x => x.IsActive,
                x => x.HasPendingSidecarChanges,
                x => x.IsLocked,
                (active, pending, locked) => active && !pending && !locked));
        // Renames files to match the saved track metadata, so it must wait until pending edits are
        // committed — otherwise it would rename to the old names (or appear to do nothing).
        SyncFilenamesCommand = ReactiveCommand.CreateFromTask(
            _syncFilenamesWorkflow.ExecuteAsync,
            _editSession.WhenAnyValue(
                x => x.IsActive,
                x => x.HasUnsavedChanges,
                x => x.IsLocked,
                (active, unsaved, locked) => active && !unsaved && !locked));
        SyncFolderNameCommand = ReactiveCommand.Create(SyncFolderName);
    }

    // The optimistic-concurrency guard shared by the save and write-tags workflows; owns the pre-write
    // version check and the dismissable "changed elsewhere" notice. The view binds to it through
    // Editor.Persistence.Conflict.
    public AlbumSaveConflictGate Conflict { get; }

    public ICommand SaveCommand { get; }

    public ICommand WriteTagsCommand { get; }

    public ICommand SyncFilenamesCommand { get; }

    public ICommand SyncFolderNameCommand { get; }

    // True when the album's folder no longer matches its metadata, so the view offers a one-click sync.
    public bool FolderSyncRequired
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // Clears both folder-sync flags — called by the editor when entering or leaving edit mode.
    public void ResetFolderSync()
    {
        _editSession.FolderSyncPending = false;
        FolderSyncRequired = false;
    }

    // Loads the saved persistence state for editing (each track's sidecar + fingerprint badge and the
    // album sidecar) and records whether the folder needs a sync. Invoked by the editor once edit mode is
    // active so the UI is already responsive while this runs.
    public async Task LoadSavedStateAsync(TrackCollection collection)
    {
        FolderSyncRequired = await _stateLoader.LoadSavedStateAsync(_host.Tracks, collection, _editSession);
    }

    // Runs the save workflow, then clears the view-bound folder-sync prompt on success. (The workflow
    // already cleared the session's FolderSyncPending flag at the point that matters for CanSave.)
    private async Task SaveAsync()
    {
        if (await _saveWorkflow.ExecuteAsync() == AlbumSaveOutcome.Saved)
        {
            FolderSyncRequired = false;
        }
    }

    private void SyncFolderName()
    {
        _editSession.FolderSyncPending = true;
        FolderSyncRequired = false;
        _editSession.RaiseDirtyChanged();
    }
}