// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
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
// The fingerprint scan and the write commands (save, write-tags, filename/folder sync) live on the
// Fingerprint and Persistence child view models, which share this editor's EditSession.
internal sealed class AlbumMetadataEditorViewModel : ViewModelBase
{
    private readonly IEditorDialogs _dialogs;
    private readonly IAlbumEditorHost _host;
    private readonly EditorStateLoader _stateLoader;

    public AlbumMetadataEditorViewModel(
        IAlbumEditorHost host,
        Func<IAlbumEditorHost, TrackEditSession, TrackFingerprintViewModel> fingerprintFactory,
        Func<IAlbumEditorHost, TrackEditSession, AlbumPersistenceViewModel> persistenceFactory,
        IEditorDialogs dialogs,
        EditorStateLoader stateLoader)
    {
        _dialogs = dialogs;
        _host = host;
        _stateLoader = stateLoader;

        EditSession = new TrackEditSession(host.Tracks, host.MoveTrack);
        Fingerprint = fingerprintFactory(host, EditSession);
        Persistence = persistenceFactory(host, EditSession);

        EditSession.WhenAnyValue(x => x.IsActive).Subscribe(_ => this.RaisePropertyChanged(nameof(IsActive)));

        EnterCommand = ReactiveCommand.CreateFromTask(EnterEditModeAsync);
        ExitEditCommand = ReactiveCommand.CreateFromTask(ExitEditAsync);
        OpenAlbumSidecarEditorCommand = ReactiveCommand.Create(
            OpenAlbumSidecarEditor, this.WhenAnyValue(x => x.IsActive));
    }

    public TrackEditSession EditSession { get; }

    // The fingerprint-scan workflow; owns its own progress/cancellation state and locks the session
    // while running. The view binds to it through Editor.Fingerprint.
    public TrackFingerprintViewModel Fingerprint { get; }

    // The write commands (save, write-tags, filename/folder sync) and the concurrency gate. The view
    // binds to them through Editor.Persistence.
    public AlbumPersistenceViewModel Persistence { get; }

    public ICommand EnterCommand { get; }

    public ICommand ExitEditCommand { get; }

    public ICommand OpenAlbumSidecarEditorCommand { get; }

    public bool IsActive => EditSession.IsActive;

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
        EditSession.End();
    }

    // Per-track sidecar editor launcher, invoked from the track row's command (wired by the host).
    public void OpenTrackSidecarEditor(TrackViewModel vm)
    {
        ActiveTrackSidecarEditor = new TrackSidecarEditorViewModel(
            vm.OriginalSidecar, vm.ProposedSidecar, vm.Edit.Index, vm.Edit.Name, vm.Track.Duration,
            saved =>
            {
                vm.ProposedSidecar = saved;
                vm.OriginalSidecar = saved.Clone();

                if (!string.IsNullOrEmpty(saved.Title))
                {
                    vm.Edit.Name = saved.Title;
                }

                if (saved.TrackNumber > 0)
                {
                    vm.Edit.Index = saved.TrackNumber.ToString();
                }
            },
            () => ActiveTrackSidecarEditor = null,
            _dialogs);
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
                if (ReleaseDate.YearOf(sidecar.ReleaseDate) is > 0 and var year)
                {
                    EditSession.EditCollectionYear = year.ToString();
                }

                EditSession.ProposedAlbumSidecar = sidecar.Clone();
            },
            () => ActiveAlbumSidecarEditor = null,
            _dialogs);
    }

    private async Task EnterEditModeAsync()
    {
        var collection = _host.SelectedTrackCollection;
        if (collection is null)
        {
            return;
        }

        var album = collection as Models.Album;
        var year = album?.Year ?? 0;
        EditSession.Begin(collection.Name, album?.Artist ?? string.Empty, year > 0 ? year.ToString() : string.Empty);

        // Load the saved sidecar/folder state in the background — edit mode is already active so the UI
        // is responsive.
        await Task.WhenAll(_host.Tracks.Select(_stateLoader.LoadTrackStatusAsync));
        EditSession.OriginalAlbumSidecar = await _stateLoader.LoadAlbumSidecarAsync(_host.Tracks);
        EditSession.FolderOutOfSync = _stateLoader.IsFolderOutOfSync(collection);
    }

    private async Task ExitEditAsync()
    {
        if (EditSession.HasUnsavedChanges)
        {
            var leave = await _dialogs.ConfirmLeaveAsync();
            if (!leave)
            {
                return;
            }
        }

        Fingerprint.Cancel();
        ActiveAlbumSidecarEditor = null;
        EditSession.Discard();
        _host.RefreshAfterEditEnds();
    }
}
