// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Concurrent;
using System.Windows.Input;
using Album.Plugin.Albums;
using Album.Plugin.Events;
using Album.Plugin.MediaScan;
using Album.Plugin.Metadata;
using Aurena.Core;
using Aurena.Core.MessageBus;
using Avalonia.Threading;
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
    private readonly IDispatcher _dispatcher;
    private readonly ITrackFingerprintCoordinator _fingerprintCoordinator;
    private readonly IAlbumFolderSyncService _folderSyncService;
    private readonly IAlbumEditorHost _host;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IAlbumSaveCoordinator _saveCoordinator;
    private readonly ISidecarService _sidecarService;
    private readonly ITrackIdentificationService _trackIdentificationService;
    private CancellationTokenSource? _fingerprintCts;

    public AlbumMetadataEditorViewModel(
        IAlbumEditorHost host,
        IMemoryMessageBus messageBus,
        IAudioPlayService audioPlayService,
        IDispatcher dispatcher,
        IMediaPoolService mediaPoolService,
        ISidecarService sidecarService,
        ISidecarTagWriter albumTagWriter,
        IAlbumFolderSyncService folderSyncService,
        ITrackFingerprintCoordinator fingerprintCoordinator,
        IAlbumSaveCoordinator saveCoordinator,
        ITrackIdentificationService trackIdentificationService)
    {
        _host = host;
        _messageBus = messageBus;
        _audioPlayService = audioPlayService;
        _dispatcher = dispatcher;
        _mediaPoolService = mediaPoolService;
        _sidecarService = sidecarService;
        _albumTagWriter = albumTagWriter;
        _folderSyncService = folderSyncService;
        _fingerprintCoordinator = fingerprintCoordinator;
        _saveCoordinator = saveCoordinator;
        _trackIdentificationService = trackIdentificationService;

        EditSession = new TrackEditSession(host.Tracks);

        EnterCommand = ReactiveCommand.CreateFromTask(EnterEditModeAsync);
        ExitEditCommand = ReactiveCommand.CreateFromTask(ExitEditAsync);
        SaveSidecarsCommand = ReactiveCommand.CreateFromTask(
            SaveSidecarsAsync, this.WhenAnyValue(x => x.EditSession.HasUnsavedChanges));
        var notRunning = this.WhenAnyValue(x => x.IsFingerprintRunning, r => !r);
        FingerprintCommand = ReactiveCommand.CreateFromTask(RunFingerprintAsync, notRunning);
        CancelFingerprintCommand = ReactiveCommand.Create(
            CancelFingerprint, this.WhenAnyValue(x => x.IsFingerprintRunning));
        OpenAlbumSidecarEditorCommand = ReactiveCommand.Create(
            OpenAlbumSidecarEditor, this.WhenAnyValue(x => x.IsActive));
        WriteTagsFromSidecarsCommand = ReactiveCommand.CreateFromTask(
            WriteTagsFromSidecarsAsync,
            this.WhenAnyValue(
                x => x.IsActive,
                x => x.EditSession.HasPendingSidecarChanges,
                (active, pending) => active && !pending));
        // Renames files to match the saved track metadata, so it must wait until pending edits are
        // committed — otherwise it would rename to the old names (or appear to do nothing).
        SyncFilenamesCommand = ReactiveCommand.CreateFromTask(
            SyncFilenamesAsync,
            this.WhenAnyValue(
                x => x.IsActive,
                x => x.EditSession.HasUnsavedChanges,
                (active, unsaved) => active && !unsaved));
        SyncFolderNameCommand = ReactiveCommand.Create(SyncFolderName);
        DismissSaveConflictNoticeCommand = ReactiveCommand.Create(DismissSaveConflictNotice);
    }

    public TrackEditSession EditSession { get; }

    public ICommand EnterCommand { get; }

    public ICommand ExitEditCommand { get; }

    public ICommand SaveSidecarsCommand { get; }

    public ICommand FingerprintCommand { get; }

    public ICommand CancelFingerprintCommand { get; }

    public ICommand OpenAlbumSidecarEditorCommand { get; }

    public ICommand DismissSaveConflictNoticeCommand { get; }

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

    // Set when a save is rejected because another writer changed the album during the edit session. The
    // view shows it as a dismissable notice; cleared when the next save starts.
    public string? SaveConflictNotice
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public void DismissSaveConflictNotice()
    {
        SaveConflictNotice = null;
    }

    // Pre-save conflict gate: before any sidecars are written or folders moved, check whether the album's
    // DB row changed since the editor loaded it. If so, ask the user — continuing overwrites the other
    // writer's changes; cancelling aborts having touched nothing. Returns true to proceed. Adopting the
    // current version on "continue" lets the version-checked DB write through. An Empty loaded version
    // (pre-token row) opts out of the check.
    private async Task<bool> ConfirmNoConflictAsync(Models.Album album)
    {
        if (album.Version == Guid.Empty)
        {
            return true;
        }

        var current = await _trackIdentificationService.GetAlbumVersionAsync(album.Id);
        if (current is not { } currentVersion || currentVersion == album.Version)
        {
            return true;
        }

        var overwrite = await ConfirmDialog.ShowAsync(
            "Album Changed Elsewhere",
            "This album was modified by another process since you opened it. Continuing will overwrite " +
            "those changes. Continue?",
            "Overwrite");
        if (!overwrite)
        {
            return false;
        }

        // The user accepted overwriting; adopt the current version so the save's concurrency check passes.
        album.Version = currentVersion;
        return true;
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

    public bool IsFingerprintRunning
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(IsFingerprintIndeterminate));
        }
    }

    public int FingerprintProgress
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(IsFingerprintIndeterminate));
        }
    }

    public int FingerprintTotal
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsFingerprintIndeterminate => IsFingerprintRunning && FingerprintProgress == 0;

    public string FingerprintCurrentTrackName
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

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
        EditSession.EditCollectionArtist = collection.Artist;
        EditSession.EditCollectionYear = collection.Year > 0 ? collection.Year.ToString() : string.Empty;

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

        CancelFingerprint();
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

    private void CancelFingerprint()
    {
        _fingerprintCts?.Cancel();
    }

    private async Task SaveSidecarsAsync()
    {
        var collection = _host.SelectedTrackCollection;
        if (collection is null)
        {
            return;
        }

        var unreviewedCount = _host.Tracks.Count(vm => vm.HasSidecarChanges);
        if (unreviewedCount > 0)
        {
            var proceed = await ConfirmDialog.ShowAsync(
                "Unreviewed Changes",
                $"{unreviewedCount} track{(unreviewedCount == 1 ? " has" : "s have")} unreviewed sidecar changes. Continue saving anyway?",
                "Save Anyway");
            if (!proceed)
            {
                return;
            }
        }

        // Conflict gate BEFORE any sidecar/file writes, so a concurrent change is surfaced while nothing
        // has been overwritten yet.
        if (collection is Models.Album albumToSave && !await ConfirmNoConflictAsync(albumToSave))
        {
            return;
        }

        _host.ResortTracks();

        var parsedYear = uint.TryParse(EditSession.EditCollectionYear, out var yr) ? yr : collection.Year;
        var collectionName = EditSession.EditCollectionName;
        var collectionArtist = EditSession.EditCollectionArtist;

        var snapshots = _host.Tracks.Select(vm => new TrackSaveSnapshot(
            vm.Track.Id,
            vm.Track.MediaPoolId,
            vm.Track.FilePath,
            int.TryParse(vm.EditDiscNumber, out var snapDisc) && snapDisc >= 1 ? snapDisc : vm.Track.DiscNumber,
            vm.EditName,
            vm.EditIndex,
            vm.ProposedSidecar ?? vm.OriginalSidecar
        )).ToList();

        // Update in-memory model so the view reflects changes immediately.
        collection.Name = collectionName;
        collection.Artist = collectionArtist;
        collection.Year = parsedYear;
        foreach (var vm in _host.Tracks)
        {
            vm.Track.Name = vm.EditName;
            if (int.TryParse(vm.EditIndex, out var idx))
            {
                vm.Track.Index = idx;
            }

            if (int.TryParse(vm.EditDiscNumber, out var disc) && disc >= 1)
            {
                vm.Track.DiscNumber = disc;
            }

            // Mirror the just-saved recording id onto the in-memory track so the view-mode fingerprint
            // badge shows on exit without waiting for a re-hydration from the database.
            vm.ApplyMbRecordingId((vm.ProposedSidecar ?? vm.OriginalSidecar)?.MbRecordingId);
        }

        _host.RebuildItems();
        _host.SyncCollectionHeader();
        if (collection is Models.Album savedAlbum)
        {
            _messageBus.Publish(new AlbumUpdatedEvent(savedAlbum));
        }

        EditSession.ResetSubscriptions();

        foreach (var vm in _host.Tracks)
        {
            vm.ResetEditFields();
            vm.IsEditMode = true;
        }

        _host.UpdateMoveability();

        var preSaveOriginalName = EditSession.OriginalName;
        var preSaveOriginalArtist = EditSession.OriginalArtist;

        EditSession.CaptureOriginals(
            collectionName,
            collectionArtist,
            parsedYear > 0 ? parsedYear.ToString() : string.Empty);

        EditSession.SubscribeAll();

        var albumForSync = collection as Models.Album;
        var nameOrArtistChanged = collectionName != preSaveOriginalName || collectionArtist != preSaveOriginalArtist;
        var fileCount = 0;
        if (albumForSync is { MediaPoolId: { } syncPoolId } && (nameOrArtistChanged || EditSession.FolderSyncPending))
        {
            var dir = _mediaPoolService.Resolve(syncPoolId, albumForSync.DirectoryPath);
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
            {
                fileCount = Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Count();
            }
        }

        var hasFolderMove = albumForSync is not null && (nameOrArtistChanged || EditSession.FolderSyncPending) &&
                            fileCount > 0;
        if (hasFolderMove && _audioPlayService.PlayingTrackCollection?.CollectionId == albumForSync!.CollectionId)
        {
            _audioPlayService.Stop();
        }

        var saveRequest = new AlbumSaveRequest(
            snapshots, collectionName, collectionArtist, parsedYear, hasFolderMove, fileCount,
            albumForSync, EditSession.ProposedAlbumSidecar, EditSession.OriginalAlbumSidecar);

        SaveConflictNotice = null;
        AlbumSaveResult? saveResult = null;
        await SaveAlbumProgressDialog.ShowAsync(hasFolderMove,
            async reporter => saveResult = await _saveCoordinator.ExecuteAsync(reporter, saveRequest));

        if (saveResult?.Conflict == true)
        {
            // Another writer changed the album while it was open. The library was reloaded to their
            // version (OnAlbumUpdated refreshed the header), so leave the edit session dirty and warn the
            // user instead of recapturing state as if our write had won.
            SaveConflictNotice =
                "This album was changed elsewhere while you were editing, so it wasn't updated in the " +
                "library. It's been reloaded to the latest version — review and save again to re-apply.";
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
        if (_host.SelectedTrackCollection is Models.Album albumToTag && !await ConfirmNoConflictAsync(albumToTag))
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

        if (_host.SelectedTrackCollection is Models.Album album && albumSidecar is not null)
        {
            var parsedYear = albumSidecar.ReleaseDate.Length >= 4
                             && uint.TryParse(albumSidecar.ReleaseDate[..4], out var yr)
                ? yr
                : 0u;

            var outcome = await _trackIdentificationService.UpdateAlbumDetailsAsync(
                album.Id,
                string.IsNullOrEmpty(albumSidecar.ReleaseName) ? album.Name : albumSidecar.ReleaseName,
                string.IsNullOrEmpty(albumSidecar.ArtistName) ? album.Artist : albumSidecar.ArtistName,
                parsedYear > 0 ? parsedYear : album.Year,
                workItems.Select(w => w.AbsPath).ToList(),
                album.Version);
            if (outcome == AlbumUpdateOutcome.Conflict)
            {
                SaveConflictNotice =
                    "This album was changed elsewhere while you were editing, so it wasn't updated in the " +
                    "library. It's been reloaded to the latest version — review and save again to re-apply.";
                return;
            }
        }

        await Task.WhenAll(dbSnapshots
            .Where(s => s.Sidecar is not null)
            .Select(s => _trackIdentificationService.UpdateTrackDetailsAsync(
                s.Id,
                s.Sidecar!.Title,
                (int)s.Sidecar.TrackNumber,
                (int)s.Sidecar.DiscNumber,
                s.Sidecar.MbRecordingId)));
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

    private async Task RunFingerprintAsync()
    {
        _fingerprintCts?.Dispose();
        _fingerprintCts = new CancellationTokenSource();
        var ct = _fingerprintCts.Token;

        _trackIdentificationService.ClearCache();

        IsFingerprintRunning = true;
        FingerprintProgress = 0;
        FingerprintCurrentTrackName = "Starting scan...";

        try
        {
            var trackPaths = new List<(TrackViewModel Vm, string AbsPath)>();
            var sortedTracks = _host.Tracks
                .OrderBy(vm => vm.Track.DiscNumber)
                .ThenBy(vm => vm.Track.Index);

            foreach (var vm in sortedTracks)
            {
                vm.FingerprintStatus = TrackFingerprintStatus.None;
                vm.FingerprintTooltip = string.Empty;
                vm.FingerprintRecording = null;
                vm.ChosenRelease = null;
                vm.IsFingerprintScanning = false;

                if (_mediaPoolService.GetById(vm.Track.MediaPoolId) is null)
                {
                    vm.FingerprintStatus = TrackFingerprintStatus.Failed;
                    vm.FingerprintTooltip = "Track's media pool was not found";
                    continue;
                }

                vm.IsFingerprintScanning = true;
                vm.IsScanRunning = true;
                trackPaths.Add((vm, _mediaPoolService.Resolve(vm.Track.MediaPoolId, vm.Track.FilePath)));
            }

            FingerprintTotal = Math.Max(1, trackPaths.Count);

            var pathToVm = trackPaths.ToDictionary(x => x.AbsPath, x => x.Vm);
            var results = new ConcurrentDictionary<string, FileScanResult>();

            await _trackIdentificationService.IdentifyTracksAsync(
                trackPaths.Select(x => x.AbsPath).ToList(),
                null,
                true,
                result =>
                {
                    results[result.FilePath] = result;
                    _dispatcher.Post(() =>
                    {
                        if (!pathToVm.TryGetValue(result.FilePath, out var vm))
                        {
                            return;
                        }

                        vm.IsFingerprintScanning = false;
                        vm.FingerprintRecording = result.Recording;
                        vm.FingerprintStatus = result.Status switch
                        {
                            FileScanStatus.Matched => TrackFingerprintStatus.Matched,
                            FileScanStatus.LowConfidence => TrackFingerprintStatus.LowConfidence,
                            FileScanStatus.NoMatch => TrackFingerprintStatus.NoMatch,
                            _ => TrackFingerprintStatus.Failed
                        };
                        vm.FingerprintTooltip = _fingerprintCoordinator.BuildTooltip(result);
                        FingerprintCurrentTrackName =
                            $"Currently scanning: {vm.Track.Name}";
                        FingerprintProgress++;
                    }, DispatcherPriority.Normal);
                },
                ct);

            ct.ThrowIfCancellationRequested();

            var totalTracks = trackPaths.Count;

            var recordings = trackPaths
                .Select(tp => results.TryGetValue(tp.AbsPath, out var r) ? r.Recording : null)
                .Where(r => r is not null)
                .Select(r => r!)
                .ToList();

            var topReleases = _fingerprintCoordinator.FindCandidates(recordings, totalTracks);

            var winner = topReleases.Count == 0
                ? null
                : await AlbumPickerDialog.ShowAsync(
                    topReleases,
                    EditSession.EditCollectionName,
                    EditSession.EditCollectionArtist,
                    EditSession.EditCollectionYear);

            // Build inputs from the results dictionary (populated synchronously) rather than
            // vm.FingerprintRecording, which is set via dispatcher.Post and may not have run yet.
            var inputs = trackPaths
                .Where(tp => results.TryGetValue(tp.AbsPath, out var r) && r.Recording is not null)
                .Select(tp => new FingerprintTrackInput(
                    tp.AbsPath, results[tp.AbsPath].Recording!, tp.Vm.EditIndex, tp.Vm.Track.DiscNumber))
                .ToList();

            var outcome = await _fingerprintCoordinator.ResolveOutcomeAsync(winner, inputs, ct);

            if (outcome.CollectionName is not null)
            {
                EditSession.EditCollectionName = outcome.CollectionName;
            }

            if (outcome.CollectionArtist is not null)
            {
                EditSession.EditCollectionArtist = outcome.CollectionArtist;
            }

            if (outcome.CollectionYear is not null)
            {
                EditSession.EditCollectionYear = outcome.CollectionYear;
            }

            if (outcome.AlbumSidecar is not null)
            {
                EditSession.ProposedAlbumSidecar = outcome.AlbumSidecar;
            }

            foreach (var trackOutcome in outcome.Tracks)
            {
                if (!pathToVm.TryGetValue(trackOutcome.Key, out var vm))
                {
                    continue;
                }

                vm.ChosenRelease = trackOutcome.ChosenRelease;
                vm.EditName = trackOutcome.Name;
                vm.ProposedSidecar = trackOutcome.ProposedSidecar;
            }
        }
        catch (OperationCanceledException)
        {
            // Cancelled — leave partial results visible.
        }
        finally
        {
            FingerprintProgress = FingerprintTotal;
            FingerprintCurrentTrackName = string.Empty;
            IsFingerprintRunning = false;
            _fingerprintCts?.Dispose();
            _fingerprintCts = null;
            foreach (var vm in _host.Tracks)
            {
                vm.IsFingerprintScanning = false;
                vm.IsScanRunning = false;
            }
        }
    }
}