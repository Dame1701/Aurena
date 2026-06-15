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
using Aurena.Core.Models;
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
        var notRunning = this.WhenAnyValue(x => x.IsFingerprintRunning, r => !r);
        // CanSave already folds in the session lock (held while a scan runs), so a header edit that marks
        // the session dirty mid-scan won't re-enable saving.
        SaveSidecarsCommand = ReactiveCommand.CreateFromTask(
            SaveSidecarsAsync, this.WhenAnyValue(x => x.EditSession.CanSave));
        FingerprintCommand = ReactiveCommand.CreateFromTask(RunFingerprintAsync, notRunning);
        CancelFingerprintCommand = ReactiveCommand.Create(
            CancelFingerprint, this.WhenAnyValue(x => x.IsFingerprintRunning));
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

            // A running scan is the one thing that currently locks editing, so it drives the session's
            // single lock that every mutating command observes.
            EditSession.IsLocked = value;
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
        return collection is not Models.Album albumToSave || await ConfirmNoConflictAsync(albumToSave);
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
        SaveConflictNotice = null;
        AlbumSaveResult? saveResult = null;
        await SaveAlbumProgressDialog.ShowAsync(request.HasFolderMove,
            async reporter => saveResult = await _saveCoordinator.ExecuteAsync(reporter, request));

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
                SaveConflictNotice =
                    "This album was changed elsewhere while you were editing, so it wasn't updated in the " +
                    "library. It's been reloaded to the latest version — review and save again to re-apply.";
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
            var trackPaths = PrepareTracksForScan();
            FingerprintTotal = Math.Max(1, trackPaths.Count);

            var pathToVm = trackPaths.ToDictionary(x => x.AbsPath, x => x.Vm);
            var results = await ScanTracksAsync(trackPaths, pathToVm, ct);

            ct.ThrowIfCancellationRequested();

            var winner = await PickWinnerAsync(trackPaths, results);

            // Build inputs from the results dictionary (populated synchronously) rather than
            // vm.FingerprintRecording, which is set via dispatcher.Post and may not have run yet.
            var inputs = AlbumEditOperations.BuildScanInputs(trackPaths, results);
            var outcome = await _fingerprintCoordinator.ResolveOutcomeAsync(winner, inputs, ct);
            AlbumEditOperations.ApplyFingerprintOutcome(outcome, EditSession, pathToVm);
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

    // Resets each track's fingerprint badge and marks the pooled ones as scanning, returning the
    // (view model, absolute path) pairs to scan in disc/track order. Tracks whose media pool is missing
    // are flagged failed and excluded.
    private List<(TrackViewModel Vm, string AbsPath)> PrepareTracksForScan()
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

        return trackPaths;
    }

    // Runs the identification scan, updating each track's badge and the progress readout on the UI
    // thread as results arrive, and returns the raw results keyed by absolute path.
    private async Task<ConcurrentDictionary<string, FileScanResult>> ScanTracksAsync(
        IReadOnlyList<(TrackViewModel Vm, string AbsPath)> trackPaths,
        IReadOnlyDictionary<string, TrackViewModel> pathToVm,
        CancellationToken ct)
    {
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
                    FingerprintCurrentTrackName = $"Currently scanning: {vm.Track.Name}";
                    FingerprintProgress++;
                }, DispatcherPriority.Normal);
            },
            ct);

        return results;
    }

    // Ranks release candidates from the matched recordings and, when there are any, asks the user to
    // pick the winning release (seeded with the current album fields). Returns null when nothing matched.
    private async Task<Models.ReleaseCandidate?> PickWinnerAsync(
        IReadOnlyList<(TrackViewModel Vm, string AbsPath)> trackPaths,
        IReadOnlyDictionary<string, FileScanResult> results)
    {
        var recordings = trackPaths
            .Select(tp => results.TryGetValue(tp.AbsPath, out var r) ? r.Recording : null)
            .Where(r => r is not null)
            .Select(r => r!)
            .ToList();

        var topReleases = _fingerprintCoordinator.FindCandidates(recordings, trackPaths.Count);
        if (topReleases.Count == 0)
        {
            return null;
        }

        return await AlbumPickerDialog.ShowAsync(
            topReleases,
            EditSession.EditCollectionName,
            EditSession.EditCollectionArtist,
            EditSession.EditCollectionYear);
    }
}