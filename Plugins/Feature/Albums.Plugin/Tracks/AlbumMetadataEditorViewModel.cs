// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Windows.Input;
using Albums.Plugin.Metadata;
using Aurena.UI;
using ReactiveUI;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Tracks;

// The album metadata-editing half of the track list, split out of TrackListViewModel: the IsEditMode
// lifecycle, the edit session, and the sidecar-editor overlays. Reaches the underlying track list
// through IAlbumEditorHost; the list, selection, playback and navigation stay on TrackListViewModel.
// The fingerprint scan and the write workflows (save, write-tags, filename/folder sync) live on the
// Fingerprint and Persistence child view models, which share this editor's EditSession.
internal sealed class AlbumMetadataEditorViewModel : ViewModelBase
{
    private readonly IAlbumEditorHost _host;

    public AlbumMetadataEditorViewModel(
        IAlbumEditorHost host,
        Func<IAlbumEditorHost, TrackEditSession, TrackFingerprintViewModel> fingerprintFactory,
        Func<IAlbumEditorHost, TrackEditSession, AlbumPersistenceViewModel> persistenceFactory)
    {
        _host = host;

        EditSession = new TrackEditSession(host.Tracks);
        Fingerprint = fingerprintFactory(host, EditSession);
        Persistence = persistenceFactory(host, EditSession);

        EnterCommand = ReactiveCommand.CreateFromTask(EnterEditModeAsync);
        ExitEditCommand = ReactiveCommand.CreateFromTask(ExitEditAsync);
        OpenAlbumSidecarEditorCommand = ReactiveCommand.Create(
            OpenAlbumSidecarEditor, this.WhenAnyValue(x => x.IsActive));
    }

    public TrackEditSession EditSession { get; }

    // The fingerprint-scan workflow; owns its own progress/cancellation state and locks the session
    // while running. The view binds to it through Editor.Fingerprint.
    public TrackFingerprintViewModel Fingerprint { get; }

    // The write workflows (save, write-tags, filename/folder sync) and the concurrency gate. The view
    // binds to them through Editor.Persistence.
    public AlbumPersistenceViewModel Persistence { get; }

    public ICommand EnterCommand { get; }

    public ICommand ExitEditCommand { get; }

    public ICommand OpenAlbumSidecarEditorCommand { get; }

    public bool IsActive
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            EditSession.IsActive = value;
        }
    }

    public TrackSidecarEditorViewModel? ActiveTrackSidecarEditor
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasActiveOverlay));
        }
    }

    public AlbumSidecarEditorViewModel? ActiveAlbumSidecarEditor
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasActiveOverlay));
        }
    }

    public bool HasActiveOverlay => ActiveTrackSidecarEditor is not null || ActiveAlbumSidecarEditor is not null;

    // Forced exit when the list navigates to a different album (no unsaved-changes prompt — the new
    // album's tracks have already replaced the editable set).
    public void Deactivate()
    {
        IsActive = false;
    }

    // Per-track sidecar editor launcher, invoked from the track row's command (wired by the host).
    public void OpenTrackSidecarEditor(TrackViewModel vm)
    {
        ActiveTrackSidecarEditor = new TrackSidecarEditorViewModel(vm, () => ActiveTrackSidecarEditor = null);
    }

    private void OpenAlbumSidecarEditor()
    {
        ActiveAlbumSidecarEditor = new AlbumSidecarEditorViewModel(
            EditSession.OriginalAlbumSidecar,
            EditSession.ProposedAlbumSidecar,
            sidecar =>
            {
                EditSession.OriginalAlbumSidecar = sidecar.Clone();
                EditSession.EditCollectionName = sidecar.ReleaseName;
                EditSession.EditCollectionArtist = sidecar.ArtistName;
                var yearStr = sidecar.ReleaseDate;
                if (yearStr.Length >= 4 && uint.TryParse(yearStr[..4], out var y))
                {
                    EditSession.EditCollectionYear = y.ToString();
                }

                EditSession.ProposedAlbumSidecar = sidecar.Clone();
            },
            () => ActiveAlbumSidecarEditor = null);
    }

    private async Task EnterEditModeAsync()
    {
        var collection = _host.SelectedTrackCollection;
        if (collection is null)
        {
            return;
        }

        Persistence.ResetFolderSync();

        EditSession.EditCollectionName = collection.Name;
        EditSession.EditCollectionArtist = (collection as Models.Album)?.Artist ?? string.Empty;
        var collectionYear = (collection as Models.Album)?.Year ?? 0;
        EditSession.EditCollectionYear = collectionYear > 0 ? collectionYear.ToString() : string.Empty;

        EditSession.OriginalAlbumSidecar = null;
        EditSession.ProposedAlbumSidecar = null;

        foreach (var vm in _host.Tracks)
        {
            vm.ResetEditFields();
            vm.IsEditMode = true;
            vm.OriginalSidecar = null;
            vm.ProposedSidecar = null;
            vm.FingerprintStatus = TrackFingerprintStatus.None;
            vm.FingerprintTooltip = string.Empty;
        }

        EditSession.CaptureOriginals(
            EditSession.EditCollectionName,
            EditSession.EditCollectionArtist,
            EditSession.EditCollectionYear);

        EditSession.ResetSubscriptions();
        EditSession.SubscribeAll();

        IsActive = true;

        // Load the saved sidecar/folder state in the background — edit mode is already active so the UI
        // is responsive.
        await Persistence.LoadSavedStateAsync(collection);
    }

    private async Task ExitEditAsync()
    {
        if (EditSession.HasUnsavedChanges)
        {
            var leave = await UnsavedChangesDialog.ShowAsync();
            if (!leave)
            {
                return;
            }
        }

        Fingerprint.Cancel();
        Persistence.ResetFolderSync();
        ActiveAlbumSidecarEditor = null;
        EditSession.OriginalAlbumSidecar = null;
        EditSession.ProposedAlbumSidecar = null;
        EditSession.ResetSubscriptions();

        // Leaving without saving discards the reordering too — the rows moved live as they were
        // dragged, so they have to go back to the order the album is actually stored in.
        EditSession.RestoreOriginalOrder();

        foreach (var vm in _host.Tracks)
        {
            vm.IsEditMode = false;
        }

        IsActive = false;
        _host.RebuildItems();
    }
}