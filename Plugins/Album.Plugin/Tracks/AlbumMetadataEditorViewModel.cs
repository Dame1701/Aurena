// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Album.Plugin.Albums;
using Album.Plugin.Events;
using Album.Plugin.MediaScan;
using Album.Plugin.Metadata;
using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using ReactiveUI;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Tracks;

// The album metadata-editing half of the track list, split out of TrackListViewModel: the IsEditMode
// lifecycle, the edit session, and the heavy orchestration workflows (save, write-tags, fingerprint,
// filename/folder sync, sidecar editors). Reaches the underlying track list through IAlbumEditorHost;
// the list, selection, playback and navigation stay on TrackListViewModel.
internal sealed class AlbumMetadataEditorViewModel : ReactiveObject
{
    private readonly ISidecarTagWriter _albumTagWriter;
    private readonly IAudioPlayService _audioPlayService;
    private readonly ITrackFingerprintCoordinator _fingerprintCoordinator;
    private readonly IAlbumFolderSyncService _folderSyncService;
    private readonly IAlbumEditorHost _host;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IAlbumSaveCoordinator _saveCoordinator;
    private readonly ISidecarService _sidecarService;
    private readonly ITrackIdentificationService _trackIdentificationService;

    public AlbumMetadataEditorViewModel(
        IAlbumEditorHost host,
        IMemoryMessageBus messageBus,
        IAudioPlayService audioPlayService,
        IMediaPoolService mediaPoolService,
        ISidecarService sidecarService,
        ISidecarTagWriter albumTagWriter,
        IAlbumFolderSyncService folderSyncService,
        ITrackFingerprintCoordinator fingerprintCoordinator,
        IAlbumSaveCoordinator saveCoordinator,
        ITrackIdentificationService trackIdentificationService,
        Func<IAlbumEditorHost, TrackEditSession, TrackFingerprintViewModel> fingerprintFactory)
    {
        _host = host;
        _messageBus = messageBus;
        _audioPlayService = audioPlayService;
        _mediaPoolService = mediaPoolService;
        _sidecarService = sidecarService;
        _albumTagWriter = albumTagWriter;
        _folderSyncService = folderSyncService;
        _fingerprintCoordinator = fingerprintCoordinator;
        _saveCoordinator = saveCoordinator;
        _trackIdentificationService = trackIdentificationService;

        EditSession = new TrackEditSession(host.Tracks);
        Fingerprint = fingerprintFactory(host, EditSession);
        Conflict = new AlbumSaveConflictGate(trackIdentificationService);

        EnterCommand = ReactiveCommand.CreateFromTask(EnterEditModeAsync);
        ExitEditCommand = ReactiveCommand.CreateFromTask(ExitEditAsync);
        // CanSave already folds in the session lock (held while a scan runs), so a header edit that marks
        // the session dirty mid-scan won't re-enable saving.
        SaveSidecarsCommand = ReactiveCommand.CreateFromTask(
            SaveSidecarsAsync, this.WhenAnyValue(x => x.EditSession.CanSave));
        OpenAlbumSidecarEditorCommand = ReactiveCommand.Create(
            OpenAlbumSidecarEditor, this.WhenAnyValue(x => x.IsActive));
        // Disabled while the session is locked (a scan is running) alongside the other mutating edit
        // commands: a running fingerprint is about to overwrite the very sidecars/metadata these write.
        WriteTagsFromSidecarsCommand = ReactiveCommand.CreateFromTask(
            WriteTagsFromSidecarsAsync,
            this.WhenAnyValue(
                x => x.IsActive,
                x => x.EditSession.HasPendingSidecarChanges,
                x => x.EditSession.IsLocked,
                (active, pending, locked) => active && !pending && !locked));
        // Renames files to match the saved track metadata, so it must wait until pending edits are
        // committed — otherwise it would rename to the old names (or appear to do nothing).
        SyncFilenamesCommand = ReactiveCommand.CreateFromTask(
            SyncFilenamesAsync,
            this.WhenAnyValue(
                x => x.IsActive,
                x => x.EditSession.HasUnsavedChanges,
                x => x.EditSession.IsLocked,
                (active, unsaved, locked) => active && !unsaved && !locked));
        SyncFolderNameCommand = ReactiveCommand.Create(SyncFolderName);
    }

    public TrackEditSession EditSession { get; }

    // The fingerprint-scan workflow; owns its own progress/cancellation state and locks the session
    // while running. The view binds to it through Editor.Fingerprint.
    public TrackFingerprintViewModel Fingerprint { get; }

    // The optimistic-concurrency guard shared by the save and write-tags workflows; owns the pre-write
    // version check and the dismissable "changed elsewhere" notice. The view binds to it through
    // Editor.Conflict.
    public AlbumSaveConflictGate Conflict { get; }

    public ICommand EnterCommand { get; }

    public ICommand ExitEditCommand { get; }

    public ICommand SaveSidecarsCommand { get; }

    public ICommand OpenAlbumSidecarEditorCommand { get; }

    public ICommand WriteTagsFromSidecarsCommand { get; }

    public ICommand SyncFilenamesCommand { get; }

    public ICommand SyncFolderNameCommand { get; }

    public bool IsActive
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            EditSession.IsActive = value;
        }
    }

    public bool FolderSyncRequired
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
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

        EditSession.FolderSyncPending = false;
        FolderSyncRequired = false;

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

        _host.UpdateMoveability();
        IsActive = true;

        // Load sidecars in the background — edit mode is already active so the UI is responsive.
        await Task.WhenAll(_host.Tracks.Select(LoadSidecarStatusAsync));

        var firstPooled =
            _host.Tracks.FirstOrDefault(vm => _mediaPoolService.GetById(vm.Track.MediaPoolId) is not null);
        if (firstPooled is not null)
        {
            var absPath = _mediaPoolService.Resolve(firstPooled.Track.MediaPoolId, firstPooled.Track.FilePath);
            var albumDir = Path.GetDirectoryName(absPath);
            if (albumDir is not null)
            {
                EditSession.OriginalAlbumSidecar = await _sidecarService.ReadAlbumAsync(albumDir);
            }
        }

        if (collection is Models.Album syncCheckAlbum && syncCheckAlbum.MediaPool is not null)
        {
            var poolRoot = syncCheckAlbum.MediaPool.RootPath;
            var artistFolder = FileUtilities.SanitizeFileName(syncCheckAlbum.Artist, "Unknown Artist");
            var albumFolder = FileUtilities.SanitizeFileName(syncCheckAlbum.Name, "Unknown Album");
            var expectedDir = Path.Combine(poolRoot, artistFolder, albumFolder);
            var actualDir = FileUtilities.ToAbsolutePath(poolRoot, syncCheckAlbum.DirectoryPath);
            FolderSyncRequired = !string.IsNullOrEmpty(syncCheckAlbum.DirectoryPath)
                                 && !string.Equals(actualDir, expectedDir, StringComparison.OrdinalIgnoreCase);
        }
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
        EditSession.FolderSyncPending = false;
        FolderSyncRequired = false;
        ActiveAlbumSidecarEditor = null;
        EditSession.OriginalAlbumSidecar = null;
        EditSession.ProposedAlbumSidecar = null;
        EditSession.ResetSubscriptions();

        foreach (var vm in _host.Tracks)
        {
            vm.IsEditMode = false;
        }

        IsActive = false;
    }

    private async Task SaveSidecarsAsync()
    {
        var collection = _host.SelectedTrackCollection;
        if (collection is null || !await ConfirmSaveAsync(collection))
        {
            return;
        }

        _host.ResortTracks();

        var parsedYear = uint.TryParse(EditSession.EditCollectionYear, out var yr)
            ? yr
            : (collection as Models.Album)?.Year ?? 0;
        var name = EditSession.EditCollectionName;
        var artist = EditSession.EditCollectionArtist;

        // Snapshot the edits, then mirror them onto the in-memory model so the view updates immediately.
        var snapshots = AlbumEditOperations.BuildSnapshots(_host.Tracks);
        AlbumEditOperations.ApplyToInMemoryModel(collection, _host.Tracks, name, artist, parsedYear);

        _host.RebuildItems();
        _host.SyncCollectionHeader();
        if (collection is Models.Album savedAlbum)
        {
            _messageBus.Publish(new AlbumUpdatedEvent(savedAlbum));
        }

        // Capture the pre-save originals before recapturing the baseline, so the folder-sync decision can
        // still see whether the name/artist changed.
        var (preSaveName, preSaveArtist) = (EditSession.OriginalName, EditSession.OriginalArtist);
        RecaptureEditBaseline(name, artist, parsedYear);

        var request = PrepareSaveRequest(collection, snapshots, name, artist, parsedYear, preSaveName, preSaveArtist);
        await ExecuteSaveAsync(request);
    }

    // The two pre-save gates: warn about unreviewed sidecar changes, then surface a concurrent edit
    // before anything is written. Returns false to abort the save.
    private async Task<bool> ConfirmSaveAsync(TrackCollection collection)
    {
        var unreviewedCount = _host.Tracks.Count(vm => vm.HasSidecarChanges);
        if (unreviewedCount > 0)
        {
            var proceed = await ConfirmDialog.ShowAsync(
                "Unreviewed Changes",
                $"{unreviewedCount} track{(unreviewedCount == 1 ? " has" : "s have")} unreviewed sidecar changes. Continue saving anyway?",
                "Save Anyway");
            if (!proceed)
            {
                return false;
            }
        }

        // Conflict gate BEFORE any sidecar/file writes, so a concurrent change is surfaced while nothing
        // has been overwritten yet.
        return collection is not Models.Album albumToSave || await Conflict.ConfirmNoConflictAsync(albumToSave);
    }

    // Resets the edit session to a clean baseline at the just-saved values: tears down the change
    // subscriptions, clears each track's edit fields, recaptures the originals, then re-subscribes.
    private void RecaptureEditBaseline(string name, string artist, uint year)
    {
        EditSession.ResetSubscriptions();

        foreach (var vm in _host.Tracks)
        {
            vm.ResetEditFields();
            vm.IsEditMode = true;
        }

        _host.UpdateMoveability();
        EditSession.CaptureOriginals(name, artist, year > 0 ? year.ToString() : string.Empty);
        EditSession.SubscribeAll();
    }

    // Decides whether the album folder must move (name/artist changed, or a sync was explicitly
    // requested, and there are files to move), stops playback if so, and assembles the save request.
    private AlbumSaveRequest PrepareSaveRequest(
        TrackCollection collection,
        IReadOnlyList<TrackSaveSnapshot> snapshots,
        string name,
        string artist,
        uint year,
        string preSaveName,
        string preSaveArtist)
    {
        var album = collection as Models.Album;
        var nameOrArtistChanged = name != preSaveName || artist != preSaveArtist;

        var fileCount = 0;
        if (album is { MediaPoolId: { } syncPoolId } && (nameOrArtistChanged || EditSession.FolderSyncPending))
        {
            var dir = _mediaPoolService.Resolve(syncPoolId, album.DirectoryPath);
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
            {
                fileCount = Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Count();
            }
        }

        var hasFolderMove = album is not null && (nameOrArtistChanged || EditSession.FolderSyncPending) &&
                            fileCount > 0;
        if (hasFolderMove && _audioPlayService.PlayingTrackCollection?.CollectionId == album!.CollectionId)
        {
            _audioPlayService.Stop();
        }

        return new AlbumSaveRequest(
            snapshots, name, artist, year, hasFolderMove, fileCount,
            album, EditSession.ProposedAlbumSidecar, EditSession.OriginalAlbumSidecar);
    }

    // Runs the save through the coordinator behind the progress dialog, then either surfaces a
    // concurrency conflict or finalises the session: adopt the written album sidecar, clear pending
    // folder-sync, recapture track state, and reload each track's saved sidecar.
    private async Task ExecuteSaveAsync(AlbumSaveRequest request)
    {
        Conflict.Clear();
        AlbumSaveResult? saveResult = null;
        await SaveAlbumProgressDialog.ShowAsync(request.HasFolderMove,
            async reporter => saveResult = await _saveCoordinator.ExecuteAsync(reporter, request));

        if (saveResult?.Conflict == true)
        {
            // Another writer changed the album while it was open. The library was reloaded to their
            // version (OnAlbumUpdated refreshed the header), so leave the edit session dirty and warn the
            // user instead of recapturing state as if our write had won.
            Conflict.RaiseReloaded();
            return;
        }

        if (saveResult?.WrittenAlbumSidecar is not null)
        {
            EditSession.OriginalAlbumSidecar = saveResult.WrittenAlbumSidecar;
            EditSession.ProposedAlbumSidecar = null;
        }

        EditSession.FolderSyncPending = false;
        FolderSyncRequired = false;

        EditSession.RecaptureTrackState();

        await Task.WhenAll(_host.Tracks.Select(async vm =>
        {
            await LoadSidecarStatusAsync(vm);
            vm.ProposedSidecar = null;
        }));
    }

    // Loads a track's saved sidecar and restores its fingerprint badge/tooltip from the current
    // confidence threshold, so a prior MusicBrainz match shows again on every edit-mode entry and
    // reflects any change to the minimum-confidence setting.
    private async Task LoadSidecarStatusAsync(TrackViewModel vm)
    {
        if (_mediaPoolService.GetById(vm.Track.MediaPoolId) is null)
        {
            return;
        }

        var sidecar = await _sidecarService.ReadAsync(
            _mediaPoolService.Resolve(vm.Track.MediaPoolId, vm.Track.FilePath));
        vm.OriginalSidecar = sidecar;
        (vm.FingerprintStatus, vm.FingerprintTooltip) = _fingerprintCoordinator.DescribePersistedMatch(sidecar);
    }

    private void SyncFolderName()
    {
        EditSession.FolderSyncPending = true;
        FolderSyncRequired = false;
        EditSession.RaiseDirtyChanged();
    }

    private async Task WriteTagsFromSidecarsAsync()
    {
        var workItems = _host.Tracks
            .Where(vm => _mediaPoolService.GetById(vm.Track.MediaPoolId) is not null)
            .Select(vm => (
                AbsPath: _mediaPoolService.Resolve(vm.Track.MediaPoolId, vm.Track.FilePath),
                TrackName: vm.Track.Name,
                Sidecar: vm.ProposedSidecar ?? vm.OriginalSidecar
            ))
            .ToList();

        var withSidecarCount = workItems.Count(w => w.Sidecar is not null);

        var confirmed = await ConfirmDialog.ShowAsync(
            "Write Tags from Sidecars",
            $"This will overwrite file tags for {withSidecarCount} of {workItems.Count} track{(workItems.Count == 1 ? "" : "s")} with the current sidecar data. This cannot be undone.",
            "Write Tags");
        if (!confirmed)
        {
            return;
        }

        // Conflict gate BEFORE writing any tags to files.
        if (_host.SelectedTrackCollection is Models.Album albumToTag && !await Conflict.ConfirmNoConflictAsync(albumToTag))
        {
            return;
        }

        var albumSidecar = EditSession.ProposedAlbumSidecar ?? EditSession.OriginalAlbumSidecar;

        var dbSnapshots = _host.Tracks
            .Where(vm => _mediaPoolService.GetById(vm.Track.MediaPoolId) is not null)
            .Select(vm => (
                vm.Track.Id,
                Sidecar: vm.ProposedSidecar ?? vm.OriginalSidecar
            ))
            .ToList();

        await WriteTagsProgressDialog.ShowAsync(
            workItems.Count,
            (progress, ct) => _albumTagWriter.WriteTagsFromSidecarsAsync(workItems, albumSidecar, progress, ct));

        var trackUpdates = dbSnapshots
            .Where(s => s.Sidecar is not null)
            .Select(s => new TrackDetailUpdate(
                s.Id, s.Sidecar!.Title, (int)s.Sidecar.TrackNumber, (int)s.Sidecar.DiscNumber,
                s.Sidecar.MbRecordingId))
            .ToList();

        if (_host.SelectedTrackCollection is Models.Album album)
        {
            // Album fields (from the album sidecar when there is one, otherwise unchanged) and every track's
            // details persist in one transaction under the album's concurrency check — rather than an album
            // update followed by N per-track commits — so a rejected save can't half-apply the sidecar data.
            var parsedYear = albumSidecar is not null
                             && albumSidecar.ReleaseDate.Length >= 4
                             && uint.TryParse(albumSidecar.ReleaseDate[..4], out var yr)
                ? yr
                : 0u;

            var outcome = await _trackIdentificationService.SaveAlbumEditAsync(
                album.Id,
                albumSidecar is { ReleaseName.Length: > 0 } ? albumSidecar.ReleaseName : album.Name,
                albumSidecar is { ArtistName.Length: > 0 } ? albumSidecar.ArtistName : album.Artist,
                parsedYear > 0 ? parsedYear : album.Year,
                workItems.Select(w => w.AbsPath).ToList(),
                trackUpdates,
                expectedVersion: album.Version);

            if (outcome == AlbumUpdateOutcome.Conflict)
            {
                Conflict.RaiseReloaded();
            }

            return;
        }

        // Not an album collection, so there is no album row to gate the edit against: apply the track
        // details directly.
        await Task.WhenAll(trackUpdates.Select(u => _trackIdentificationService.UpdateTrackDetailsAsync(
            u.TrackId, u.Name, u.Index, u.DiscNumber, u.MbRecordingId)));
    }

    private async Task SyncFilenamesAsync()
    {
        if (_host.SelectedTrackCollection is not Models.Album album)
        {
            return;
        }

        var pools = await _mediaPoolService.GetAllAsync();
        var poolLookup = pools.ToDictionary(p => p.Id, p => p.RootPath);

        var plan = _folderSyncService.PlanFilenameSync(_host.Tracks.Select(vm => vm.Track).ToList(), poolLookup);
        if (plan.Renames.Count == 0)
        {
            return;
        }

        if (_audioPlayService.PlayingTrackCollection?.CollectionId == album.CollectionId)
        {
            _audioPlayService.Stop();
        }

        if (plan.LockedFileNames.Count > 0)
        {
            var message =
                $"The following files are in use and cannot be renamed:\n{string.Join("\n", plan.LockedFileNames)}\n\nRename the remaining files?";
            var proceed = await ConfirmDialog.ShowAsync("Files In Use", message, "Rename Others");
            if (!proceed)
            {
                return;
            }
        }

        var result = _folderSyncService.ExecuteFilenameSync(plan);

        foreach (var (fileName, error) in result.Failures)
        {
            await ConfirmDialog.ShowAsync("Rename Failed", $"Could not rename '{fileName}': {error}", "OK");
        }

        if (result.NewRelativePaths.Count == 0)
        {
            return;
        }

        var tracksById = _host.Tracks.ToDictionary(vm => vm.Track.Id);
        foreach (var (trackId, absPath) in result.NewAbsolutePaths)
        {
            if (tracksById.TryGetValue(trackId, out var vm))
            {
                vm.Track.FilePath = absPath;
            }
        }

        await _trackIdentificationService.UpdateTrackFilePathsAsync(result.NewRelativePaths);
        EditSession.RecaptureTrackState();
        _messageBus.Publish(new AlbumUpdatedEvent(album));
    }
}
