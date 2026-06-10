// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Windows.Input;
using Album.Plugin.Albums;
using Album.Plugin.Events;
using Album.Plugin.MediaScan;
using Album.Plugin.Metadata;
using Audora.Core;
using Audora.Core.Events;
using Audora.Core.Extensions;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.Core.TypedIds;
using Audora.UI;
using Avalonia.Threading;
using DynamicData;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Tracks;

public class TrackListViewModel : ReactiveObject, IPluginDetailsViewModel
{
    private readonly ISidecarTagWriter _albumTagWriter;
    private readonly Func<Models.Album, AlbumGridItemViewModel> _albumViewModelFactory;
    private readonly IAudioPlayService _audioPlayService;
    private readonly IReadOnlyList<ITrackContextAction> _contextActions;
    private readonly IDispatcher _dispatcher;
    private readonly IAlbumFolderSyncService _folderSyncService;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IRatingService _ratingService;
    private readonly ILogger<TrackListViewModel> _logger;
    private readonly CompositeDisposable _trackSubscriptions = new();
    private readonly ITrackFingerprintCoordinator _fingerprintCoordinator;
    private readonly IAlbumSaveCoordinator _saveCoordinator;
    private readonly ISidecarService _sidecarService;
    private readonly ITrackIdentificationService _trackIdentificationService;
    private readonly ITrackStore _trackStore;
    private readonly TrackReorderController _reorder;
    private AlbumGridItemViewModel? _currentAlbumViewModel;
    private CancellationTokenSource? _fingerprintCts;

    private bool _isEditMode;

    // Items list for UI binding — may include DiscGroupHeaderViewModel entries when multi-disc.
    private List<object> _items = [];
    private int _selectedTrackIndex;

    public TrackListViewModel(
        IMemoryMessageBus messageBus,
        IAudioPlayService audioPlayService,
        IDispatcher dispatcher,
        IEnumerable<ITrackContextAction> contextActions,
        Func<Models.Album, AlbumGridItemViewModel> albumViewModelFactory,
        ITrackIdentificationService trackIdentificationService,
        IMediaPoolService mediaPoolService,
        ISidecarService sidecarService,
        ISidecarTagWriter albumTagWriter,
        IAlbumFolderSyncService folderSyncService,
        ITrackFingerprintCoordinator fingerprintCoordinator,
        IAlbumSaveCoordinator saveCoordinator,
        IRatingService ratingService,
        ITrackStore trackStore,
        ILogger<TrackListViewModel> logger)
    {
        _contextActions = contextActions.ToList();
        _ratingService = ratingService;
        _logger = logger;
        _albumViewModelFactory = albumViewModelFactory;
        _dispatcher = dispatcher;
        _messageBus = messageBus;
        _trackIdentificationService = trackIdentificationService;
        _mediaPoolService = mediaPoolService;
        _sidecarService = sidecarService;
        _albumTagWriter = albumTagWriter;
        _folderSyncService = folderSyncService;
        _fingerprintCoordinator = fingerprintCoordinator;
        _saveCoordinator = saveCoordinator;
        _trackStore = trackStore;
        EditSession = new TrackEditSession(Tracks);
        _reorder = new TrackReorderController(Tracks, GetEffectiveDiscNumber);

        _messageBus.Subscribe<MediaBrowserTrackCollectionChangedEvent>(TrackCollectionChanged)
            .BindToApplicationLifetime();
        _messageBus.Subscribe<TrackChangedEvent>(TrackChanged).BindToApplicationLifetime();
        _messageBus.Subscribe<AlbumUpdatedEvent>(OnAlbumUpdated).BindToApplicationLifetime();
        _messageBus.Subscribe<DeleteAlbumRequestEvent>(OnDeleteAlbumRequested).BindToApplicationLifetime();
        _messageBus.Subscribe<TrackRatingChangedEvent>(OnTrackRatingChanged).BindToApplicationLifetime();

        _audioPlayService = audioPlayService;

        BackToMainViewCommand = ReactiveCommand.Create(BackToAlbums);
        ItemDoubleClickedCommand = ReactiveCommand.Create<int>(ItemDoubleClicked);
        EditCommand = ReactiveCommand.CreateFromTask(EnterEditModeAsync);
        ExitEditCommand = ReactiveCommand.CreateFromTask(ExitEditAsync);
        var canSave = this.WhenAnyValue(x => x.EditSession.HasUnsavedChanges);
        SaveSidecarsCommand = ReactiveCommand.CreateFromTask(SaveSidecarsAsync, canSave);
        RenumberCommand = ReactiveCommand.Create(RenumberTracks);
        ResortTracksCommand = ReactiveCommand.Create(ResortTracks, this.WhenAnyValue(x => x.IsEditMode));
        var notRunning = this.WhenAnyValue(x => x.IsFingerprintRunning, r => !r);
        FingerprintCommand = ReactiveCommand.CreateFromTask(RunFingerprintAsync, notRunning);
        CancelFingerprintCommand = ReactiveCommand.Create(
            CancelFingerprint,
            this.WhenAnyValue(x => x.IsFingerprintRunning));
        OpenAlbumSidecarEditorCommand = ReactiveCommand.Create(
            OpenAlbumSidecarEditor,
            this.WhenAnyValue(x => x.IsEditMode));
        WriteTagsFromSidecarsCommand = ReactiveCommand.CreateFromTask(
            WriteTagsFromSidecarsAsync,
            this.WhenAnyValue(
                x => x.IsEditMode,
                x => x.EditSession.HasPendingSidecarChanges,
                (editMode, pending) => editMode && !pending));
        // Renames files to match the saved track metadata, so it must wait until pending edits are
        // committed — otherwise it would rename to the old names (or appear to do nothing).
        SyncFilenamesCommand = ReactiveCommand.CreateFromTask(
            SyncFilenamesAsync,
            this.WhenAnyValue(
                x => x.IsEditMode,
                x => x.EditSession.HasUnsavedChanges,
                (editMode, unsaved) => editMode && !unsaved));
        SyncFolderNameCommand = ReactiveCommand.Create(SyncFolderName);
    }

    public TrackEditSession EditSession { get; }

    public ICommand BackToMainViewCommand { get; }

    public ICommand ItemDoubleClickedCommand { get; }

    public ICommand EditCommand { get; }

    public ICommand ExitEditCommand { get; }

    public ICommand SaveSidecarsCommand { get; }

    public ICommand RenumberCommand { get; }

    public ICommand ResortTracksCommand { get; }

    public ICommand FingerprintCommand { get; }

    public ICommand CancelFingerprintCommand { get; }

    public ICommand OpenAlbumSidecarEditorCommand { get; }

    public ICommand WriteTagsFromSidecarsCommand { get; }

    public ICommand SyncFilenamesCommand { get; }

    public ICommand SyncFolderNameCommand { get; }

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

    // Track index within the flat Tracks list (used for playback).
    public int SelectedTrackIndex
    {
        get => _selectedTrackIndex;
        set
        {
            if (_selectedTrackIndex == value)
            {
                return;
            }

            _selectedTrackIndex = value;
            this.RaisePropertyChanged();
            this.RaisePropertyChanged(nameof(SelectedItemIndex));
        }
    }

    // UI index in the Items list (includes disc-header rows).
    public int SelectedItemIndex
    {
        get => TrackItemsBuilder.TrackIndexToItemIndex(Items, _selectedTrackIndex);
        set
        {
            var trackIndex = TrackItemsBuilder.ItemIndexToTrackIndex(Items, value);
            if (trackIndex >= 0)
            {
                SelectedTrackIndex = trackIndex;
            }
        }
    }

    public TrackCollection? SelectedTrackCollection { get; private set; }

    // Drives a fade-in of the track list: set to 0 when a new album opens (header shows instantly),
    // then to 1 once its tracks have hydrated, so the rows ease in (matching the artwork fade)
    // rather than popping. The view binds the list's Opacity to this with a 200ms transition.
    public double TracksOpacity
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = 1;

    public AlbumGridItemViewModel? CurrentAlbumViewModel
    {
        get => _currentAlbumViewModel;
        private set => this.RaiseAndSetIfChanged(ref _currentAlbumViewModel, value);
    }

    public string CollectionName
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string CollectionArtist
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public uint CollectionYear
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // Flat list of TrackViewModels — used for all editing / save logic.
    public ObservableCollection<TrackViewModel> Tracks { get; } = [];
    public IReadOnlyList<object> Items => _items;

    public bool IsEditMode
    {
        get => _isEditMode;
        private set
        {
            this.RaiseAndSetIfChanged(ref _isEditMode, value);
            EditSession.IsActive = value;
            this.RaisePropertyChanged(nameof(IsNotEditMode));
            this.RaisePropertyChanged(nameof(ShowEditButton));
        }
    }

    public bool IsNotEditMode => !_isEditMode;

    public bool CanEdit => SelectedTrackCollection?.IsEditable ?? false;

    public bool ShowEditButton => CanEdit && !_isEditMode;

    private int GetEffectiveDiscNumber(TrackViewModel vm)
    {
        return _isEditMode && int.TryParse(vm.EditDiscNumber, out var d) && d >= 1 ? d : vm.Track.DiscNumber;
    }

    private void RebuildItems()
    {
        _items = TrackItemsBuilder.Build(Tracks, GetEffectiveDiscNumber);
        this.RaisePropertyChanged(nameof(Items));
    }

    private TrackViewModel CreateTrackViewModel(Models.AlbumTrack track)
    {
        var actions = _contextActions
            .Where(a => a.CanExecute(track))
            .Select(a => new TrackContextActionViewModel(a, track))
            .ToList();
        var vm = new TrackViewModel(track) { ContextActions = actions };
        vm.MoveUpCommand = ReactiveCommand.Create(() => MoveTrackUp(vm));
        vm.MoveDownCommand = ReactiveCommand.Create(() => MoveTrackDown(vm));
        vm.OpenTrackSidecarEditorCommand = ReactiveCommand.Create(() => OpenTrackSidecarEditor(vm));
        vm.ShowInfoCommand = ReactiveCommand.CreateFromTask(async () =>
        {
            var pools = await _mediaPoolService.GetAllAsync();
            var poolLookup = pools.ToDictionary(p => p.Id, p => p.RootPath);
            if (!poolLookup.TryGetValue(vm.Track.MediaPoolId, out var root))
            {
                return;
            }

            var absolutePath = FileUtilities.ToAbsolutePath(root, vm.Track.FilePath);
            var sidecar = vm.ProposedSidecar ?? vm.OriginalSidecar ?? await _sidecarService.ReadAsync(absolutePath);
            await TrackInfoDialog.ShowAsync(vm, absolutePath, sidecar, CollectionName, CollectionArtist);
        });

        vm.Rating = _ratingService.GetRating(track.SourceId, track.Id);
        var persistRating = ReactiveCommand.CreateFromTask<int>(
            rating => _ratingService.SetRatingAsync(track.SourceId, track.Id, rating));
        persistRating.ThrownExceptions.Subscribe(ex =>
            _logger.LogUiOperationFailed("persist track rating", ex));
        _trackSubscriptions.Add(persistRating);
        _trackSubscriptions.Add(vm.WhenAnyValue(x => x.Rating)
            .Skip(1)
            .DistinctUntilChanged()
            .InvokeCommand(persistRating));

        return vm;
    }

    private void OnTrackRatingChanged(TrackRatingChangedEvent e)
    {
        if (e.SourceId != "album")
        {
            return;
        }

        _dispatcher.Post(() =>
        {
            foreach (var vm in Tracks)
            {
                if (vm.Track.Id == e.TrackId)
                {
                    vm.Rating = e.Rating;
                    vm.Track.Rating = e.Rating;
                }
            }
        });
    }

    private void MoveTrackUp(TrackViewModel vm)
    {
        if (_reorder.MoveUp(vm))
        {
            RebuildItems();
            EditSession.RaiseDirtyChanged();
        }
    }

    private void MoveTrackDown(TrackViewModel vm)
    {
        if (_reorder.MoveDown(vm))
        {
            RebuildItems();
            EditSession.RaiseDirtyChanged();
        }
    }

    private void ResortTracks()
    {
        _reorder.Resort();
        RebuildItems();
    }

    private void RenumberTracks()
    {
        _reorder.Renumber();
        EditSession.RaiseDirtyChanged();
    }

    private void BackToAlbums()
    {
        _messageBus.Publish(new MediaBrowserViewChangedEvent(MediaBrowserViewType.MediaPanels));
    }

    private void OnDeleteAlbumRequested(DeleteAlbumRequestEvent e)
    {
        if (e.Id == _currentAlbumViewModel?.Album.Id)
        {
            BackToAlbums();
        }
    }

    private void OpenTrackSidecarEditor(TrackViewModel vm)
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

    private async Task WriteTagsFromSidecarsAsync()
    {
        var pools = await _mediaPoolService.GetAllAsync();
        var poolLookup = pools.ToDictionary(p => p.Id, p => p.RootPath);

        var workItems = Tracks
            .Where(vm => poolLookup.ContainsKey(vm.Track.MediaPoolId))
            .Select(vm => (
                AbsPath: FileUtilities.ToAbsolutePath(poolLookup[vm.Track.MediaPoolId], vm.Track.FilePath),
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

        var albumSidecar = EditSession.ProposedAlbumSidecar ?? EditSession.OriginalAlbumSidecar;

        var dbSnapshots = Tracks
            .Where(vm => poolLookup.ContainsKey(vm.Track.MediaPoolId))
            .Select(vm => (
                vm.Track.Id,
                Sidecar: vm.ProposedSidecar ?? vm.OriginalSidecar
            ))
            .ToList();

        await WriteTagsProgressDialog.ShowAsync(
            workItems.Count,
            (progress, ct) => _albumTagWriter.WriteTagsFromSidecarsAsync(workItems, albumSidecar, progress, ct));

        if (SelectedTrackCollection is Models.Album album && albumSidecar is not null)
        {
            var parsedYear = albumSidecar.ReleaseDate.Length >= 4
                             && uint.TryParse(albumSidecar.ReleaseDate[..4], out var yr)
                ? yr
                : 0u;

            await _trackIdentificationService.UpdateAlbumDetailsAsync(
                album.Id,
                string.IsNullOrEmpty(albumSidecar.ReleaseName) ? album.Name : albumSidecar.ReleaseName,
                string.IsNullOrEmpty(albumSidecar.ArtistName) ? album.Artist : albumSidecar.ArtistName,
                parsedYear > 0 ? parsedYear : album.Year,
                workItems.Select(w => w.AbsPath).ToList());
        }

        await Task.WhenAll(dbSnapshots
            .Where(s => s.Sidecar is not null)
            .Select(s => _trackIdentificationService.UpdateTrackDetailsAsync(
                s.Id,
                s.Sidecar!.Title,
                (int)s.Sidecar.TrackNumber,
                (int)s.Sidecar.DiscNumber)));
    }

    private void ItemDoubleClicked(int selectedTrackIndex)
    {
        if (SelectedTrackCollection is null)
        {
            return;
        }

        _messageBus.Publish(new MediaEngineTrackChangedEvent(SelectedTrackCollection, selectedTrackIndex));
    }

    private async Task EnterEditModeAsync()
    {
        if (SelectedTrackCollection is null)
        {
            return;
        }

        EditSession.FolderSyncPending = false;
        FolderSyncRequired = false;

        EditSession.EditCollectionName = SelectedTrackCollection.Name;
        EditSession.EditCollectionArtist = SelectedTrackCollection.Artist;
        EditSession.EditCollectionYear =
            SelectedTrackCollection.Year > 0 ? SelectedTrackCollection.Year.ToString() : string.Empty;

        EditSession.OriginalAlbumSidecar = null;
        EditSession.ProposedAlbumSidecar = null;

        foreach (var vm in Tracks)
        {
            vm.ResetEditFields();
            vm.IsEditMode = true;
            vm.OriginalSidecar = null;
            vm.ProposedSidecar = null;
        }

        EditSession.CaptureOriginals(
            EditSession.EditCollectionName,
            EditSession.EditCollectionArtist,
            EditSession.EditCollectionYear);

        EditSession.ResetSubscriptions();
        EditSession.SubscribeAll();

        _reorder.UpdateMoveability();
        IsEditMode = true;

        // Load sidecars in the background — edit mode is already active so the UI is responsive.
        var pools = await _mediaPoolService.GetAllAsync();
        var poolLookup = pools.ToDictionary(p => p.Id, p => p.RootPath);

        await Task.WhenAll(Tracks.Select(async vm =>
        {
            if (!poolLookup.TryGetValue(vm.Track.MediaPoolId, out var root))
            {
                return;
            }

            vm.OriginalSidecar = await _sidecarService.ReadAsync(FileUtilities.ToAbsolutePath(root, vm.Track.FilePath));
        }));

        var firstPooled = Tracks.FirstOrDefault(vm => poolLookup.ContainsKey(vm.Track.MediaPoolId));
        if (firstPooled is not null)
        {
            var absPath =
                FileUtilities.ToAbsolutePath(poolLookup[firstPooled.Track.MediaPoolId], firstPooled.Track.FilePath);
            var albumDir = Path.GetDirectoryName(absPath);
            if (albumDir is not null)
            {
                EditSession.OriginalAlbumSidecar = await _sidecarService.ReadAlbumAsync(albumDir);
            }
        }

        if (SelectedTrackCollection is Models.Album syncCheckAlbum && syncCheckAlbum.MediaPool is not null)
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

        foreach (var vm in Tracks)
        {
            vm.IsEditMode = false;
        }

        IsEditMode = false;
    }

    private void CancelFingerprint()
    {
        _fingerprintCts?.Cancel();
    }

    private async Task SaveSidecarsAsync()
    {
        if (SelectedTrackCollection is null)
        {
            return;
        }

        var unreviewedCount = Tracks.Count(vm => vm.HasSidecarChanges);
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

        ResortTracks();

        var parsedYear = uint.TryParse(EditSession.EditCollectionYear, out var yr) ? yr : SelectedTrackCollection.Year;
        var collectionName = EditSession.EditCollectionName;
        var collectionArtist = EditSession.EditCollectionArtist;

        var snapshots = Tracks.Select(vm => new TrackSaveSnapshot(
            vm.Track.Id,
            vm.Track.MediaPoolId,
            vm.Track.FilePath,
            int.TryParse(vm.EditDiscNumber, out var snapDisc) && snapDisc >= 1 ? snapDisc : vm.Track.DiscNumber,
            vm.EditName,
            vm.EditIndex,
            vm.ProposedSidecar ?? vm.OriginalSidecar
        )).ToList();

        // Update in-memory model so the view reflects changes immediately.
        SelectedTrackCollection.Name = collectionName;
        SelectedTrackCollection.Artist = collectionArtist;
        SelectedTrackCollection.Year = parsedYear;
        foreach (var vm in Tracks)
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
        }

        RebuildItems();
        SyncCollectionHeader();
        if (SelectedTrackCollection is Models.Album savedAlbum)
        {
            _messageBus.Publish(new AlbumUpdatedEvent(savedAlbum));
        }

        EditSession.ResetSubscriptions();

        foreach (var vm in Tracks)
        {
            vm.ResetEditFields();
            vm.IsEditMode = true;
        }

        _reorder.UpdateMoveability();

        var preSaveOriginalName = EditSession.OriginalName;
        var preSaveOriginalArtist = EditSession.OriginalArtist;

        EditSession.CaptureOriginals(
            collectionName,
            collectionArtist,
            parsedYear > 0 ? parsedYear.ToString() : string.Empty);

        EditSession.SubscribeAll();

        var albumForSync = SelectedTrackCollection as Models.Album;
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

        AlbumSaveResult? saveResult = null;
        await SaveAlbumProgressDialog.ShowAsync(hasFolderMove,
            async reporter => saveResult = await _saveCoordinator.ExecuteAsync(reporter, saveRequest));

        if (saveResult?.WrittenAlbumSidecar is not null)
        {
            EditSession.OriginalAlbumSidecar = saveResult.WrittenAlbumSidecar;
            EditSession.ProposedAlbumSidecar = null;
        }

        EditSession.FolderSyncPending = false;
        FolderSyncRequired = false;

        EditSession.RecaptureTrackState();

        var reloadPools = await _mediaPoolService.GetAllAsync();
        var reloadLookup = reloadPools.ToDictionary(p => p.Id, p => p.RootPath);
        await Task.WhenAll(Tracks.Select(async vm =>
        {
            if (!reloadLookup.TryGetValue(vm.Track.MediaPoolId, out var root))
            {
                return;
            }

            vm.OriginalSidecar = await _sidecarService.ReadAsync(FileUtilities.ToAbsolutePath(root, vm.Track.FilePath));
            vm.ProposedSidecar = null;
        }));
    }

    private void SyncFolderName()
    {
        EditSession.FolderSyncPending = true;
        FolderSyncRequired = false;
        EditSession.RaiseDirtyChanged();
    }

    private async Task SyncFilenamesAsync()
    {
        if (SelectedTrackCollection is not Models.Album album)
        {
            return;
        }

        var pools = await _mediaPoolService.GetAllAsync();
        var poolLookup = pools.ToDictionary(p => p.Id, p => p.RootPath);

        var plan = _folderSyncService.PlanFilenameSync(Tracks.Select(vm => vm.Track).ToList(), poolLookup);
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

        var tracksById = Tracks.ToDictionary(vm => vm.Track.Id);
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
            var pools = await _mediaPoolService.GetAllAsync();
            var poolLookup = pools.ToDictionary(p => p.Id, p => p.RootPath);

            var trackPaths = new List<(TrackViewModel Vm, string AbsPath)>();
            var sortedTracks = Tracks
                .OrderBy(vm => vm.Track.DiscNumber)
                .ThenBy(vm => vm.Track.Index);

            foreach (var vm in sortedTracks)
            {
                vm.FingerprintStatus = TrackFingerprintStatus.None;
                vm.FingerprintTooltip = string.Empty;
                vm.FingerprintRecording = null;
                vm.ChosenRelease = null;
                vm.IsFingerprintScanning = false;

                if (!poolLookup.TryGetValue(vm.Track.MediaPoolId, out var root))
                {
                    vm.FingerprintStatus = TrackFingerprintStatus.Failed;
                    vm.FingerprintTooltip = "Track's media pool was not found";
                    continue;
                }

                vm.IsFingerprintScanning = true;
                vm.IsScanRunning = true;
                trackPaths.Add((vm, FileUtilities.ToAbsolutePath(root, vm.Track.FilePath)));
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
            foreach (var vm in Tracks)
            {
                vm.IsFingerprintScanning = false;
                vm.IsScanRunning = false;
            }
        }
    }

    // Navigation entry (host calls this on the UI thread when an album is opened). The album passed
    // is a track-less summary, so the header/artwork render instantly while the tracks hydrate
    // asynchronously via the shared store and fade in — the view switches with no perceptible wait.
    public void ShowCollection(Audora.Core.Models.TrackCollection collection, TrackId? focusTrackId)
    {
        if (collection is not Models.Album album)
        {
            return;
        }

        // Re-showing the album already open (transport "back to playing", or re-click): the tracks
        // are present and current, so just re-assert the selection — no reload, no re-fade, no
        // racing the realized ListBox.
        if (album.CollectionId == SelectedTrackCollection?.CollectionId && Tracks.Count > 0)
        {
            ReassertSelection(focusTrackId);
            return;
        }

        // New album: show the header immediately and blank the track area (faded out); tracks arrive
        // via LoadTracksAsync and fade in.
        IsEditMode = false;
        SelectedTrackCollection = album;
        _trackSubscriptions.Clear();
        Tracks.Clear();
        RebuildItems();
        TracksOpacity = 0;
        this.RaisePropertyChanged(nameof(SelectedTrackCollection));
        this.RaisePropertyChanged(nameof(CanEdit));
        this.RaisePropertyChanged(nameof(ShowEditButton));
        SyncCollectionHeader();
        UpdateCurrentAlbumViewModel();

        _ = LoadTracksAsync(album, focusTrackId);
    }

    // Hydrates the album's tracks on demand from the shared store and fades them in. Runs after the
    // header is already shown; bails if the user navigated elsewhere while the load was in flight.
    private async Task LoadTracksAsync(Models.Album album, TrackId? focusTrackId)
    {
        var hydrated = await _trackStore.GetHydratedItemAsync(album.CollectionId) as Models.Album;

        _dispatcher.Post(() =>
        {
            if (SelectedTrackCollection?.CollectionId != album.CollectionId)
            {
                return;
            }

            if (hydrated is null)
            {
                TracksOpacity = 1;
                return;
            }

            // Become the hydrated album so playback/path resolution use its tracks; carry over the
            // summary's attached media pool if the hydrated copy lacks one.
            hydrated.MediaPool ??= album.MediaPool;
            SelectedTrackCollection = hydrated;
            _trackSubscriptions.Clear();
            Tracks.Clear();
            Tracks.AddRange(hydrated.OrderedTracks.Cast<Models.AlbumTrack>().Select(CreateTrackViewModel));
            RebuildItems();
            UpdateCurrentAlbumViewModel();
            ReassertSelection(focusTrackId);
            TracksOpacity = 1;
        });
    }

    // Selects the focused track (search "go to track") or the playing track. Resets the backing
    // field first so the setter always fires even when the index is unchanged, and defers to
    // Background so the ListBox has realized the new items.
    private void ReassertSelection(TrackId? focusTrackId)
    {
        var trackIndex = focusTrackId.HasValue
            ? Tracks.Select((vm, i) => (vm, i)).FirstOrDefault(x => x.vm.Track.Id == focusTrackId.Value).i
            : _audioPlayService.PlayingTrackIndex;
        _selectedTrackIndex = -1;
        _dispatcher.Post(() => SelectedTrackIndex = trackIndex, DispatcherPriority.Background);
    }

    // Live reload of the collection already open when a HYDRATED copy is broadcast with a changed
    // track set (e.g. remote browse). Track-less summary payloads (the host's open notification) are
    // ignored here — they carry no tracks to apply. Navigation goes through ShowCollection.
    private void TrackCollectionChanged(MediaBrowserTrackCollectionChangedEvent e)
    {
        if (e.TrackCollection is not Models.Album album
            || album.CollectionId != SelectedTrackCollection?.CollectionId)
        {
            return;
        }

        if (album.OrderedTracks.Count == 0 || album.OrderedTracks.Count == Tracks.Count)
        {
            // No tracks to apply, or unchanged — just re-sync selection in case the ListBox reset.
            _dispatcher.Post(
                () => this.RaisePropertyChanged(nameof(SelectedItemIndex)),
                DispatcherPriority.Background);
            return;
        }

        SelectedTrackCollection = album;
        SyncCollectionHeader();
        UpdateCurrentAlbumViewModel();
        _trackSubscriptions.Clear();
        Tracks.Clear();
        Tracks.AddRange(album.OrderedTracks.Cast<Models.AlbumTrack>().Select(CreateTrackViewModel));
        RebuildItems();
        // Restore selection after the ListBox has processed the new items.
        _selectedTrackIndex = -1;
        _dispatcher.Post(
            () => SelectedTrackIndex = _audioPlayService.PlayingTrackIndex,
            DispatcherPriority.Background);
    }

    private void SyncCollectionHeader()
    {
        CollectionName = SelectedTrackCollection?.Name ?? string.Empty;
        CollectionArtist = SelectedTrackCollection?.Artist ?? string.Empty;
        CollectionYear = SelectedTrackCollection?.Year ?? 0;
    }

    private void UpdateCurrentAlbumViewModel()
    {
        CurrentAlbumViewModel = SelectedTrackCollection is Models.Album album
            ? _albumViewModelFactory(album)
            : null;
    }

    private void OnAlbumUpdated(AlbumUpdatedEvent e)
    {
        if (e.Album.CollectionId != SelectedTrackCollection?.CollectionId)
        {
            return;
        }

        _dispatcher.Post(() =>
        {
            // Update metadata fields in-place so SelectedTrackCollection retains its
            // resolved absolute file paths. DB-fetched albums carry relative paths and
            // replacing SelectedTrackCollection with one breaks playback.
            SelectedTrackCollection.Name = e.Album.Name;
            SelectedTrackCollection.Artist = e.Album.Artist;
            SelectedTrackCollection.Year = e.Album.Year;
            SyncCollectionHeader();
            UpdateCurrentAlbumViewModel();
        });
    }

    private void TrackChanged(TrackChangedEvent e)
    {
        SelectedTrackIndex = e.TrackIndex;
    }
}