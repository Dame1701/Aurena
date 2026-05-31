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
    private readonly IAlbumReleaseMatcher _releaseMatcher;
    private readonly IAlbumSaveCoordinator _saveCoordinator;
    private readonly AcoustIdSettings _settings;
    private readonly ISidecarService _sidecarService;
    private readonly ITrackIdentificationService _trackIdentificationService;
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
        IAlbumReleaseMatcher releaseMatcher,
        IAlbumSaveCoordinator saveCoordinator,
        IRatingService ratingService,
        ILogger<TrackListViewModel> logger,
        AcoustIdSettings settings)
    {
        _contextActions = contextActions.ToList();
        _ratingService = ratingService;
        _logger = logger;
        _albumViewModelFactory = albumViewModelFactory;
        _dispatcher = dispatcher;
        _messageBus = messageBus;
        _trackIdentificationService = trackIdentificationService;
        _mediaPoolService = mediaPoolService;
        _settings = settings;
        _sidecarService = sidecarService;
        _albumTagWriter = albumTagWriter;
        _folderSyncService = folderSyncService;
        _releaseMatcher = releaseMatcher;
        _saveCoordinator = saveCoordinator;
        EditSession = new TrackEditSession(Tracks);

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
        RenumberCommand = ReactiveCommand.Create(RenumberAndUpdateMoveability);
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
        SyncFilenamesCommand = ReactiveCommand.CreateFromTask(
            SyncFilenamesAsync,
            this.WhenAnyValue(x => x.IsEditMode));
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

    public string? CollectionArtworkPath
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

    private bool IsMultiDisc => TrackItemsBuilder.IsMultiDisc(Tracks, GetEffectiveDiscNumber);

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
        var index = Tracks.IndexOf(vm);
        if (index <= 0)
        {
            return;
        }

        Tracks.Move(index, index - 1);
        UpdateMoveability();
        RebuildItems();
        EditSession.RaiseDirtyChanged();
    }

    private void MoveTrackDown(TrackViewModel vm)
    {
        var index = Tracks.IndexOf(vm);
        if (index < 0 || index >= Tracks.Count - 1)
        {
            return;
        }

        Tracks.Move(index, index + 1);
        UpdateMoveability();
        RebuildItems();
        EditSession.RaiseDirtyChanged();
    }

    private void UpdateMoveability()
    {
        for (var i = 0; i < Tracks.Count; i++)
        {
            Tracks[i].CanMoveUp = i > 0;
            Tracks[i].CanMoveDown = i < Tracks.Count - 1;
        }
    }

    private void ResortTracks()
    {
        var sorted = Tracks
            .OrderBy(GetEffectiveDiscNumber)
            .ThenBy(vm => int.TryParse(vm.EditIndex, out var n) ? n : int.MaxValue)
            .ToList();

        for (var i = 0; i < sorted.Count; i++)
        {
            var currentIndex = Tracks.IndexOf(sorted[i]);
            if (currentIndex != i)
            {
                Tracks.Move(currentIndex, i);
            }
        }

        UpdateMoveability();
        RebuildItems();
    }

    private void RenumberAndUpdateMoveability()
    {
        var multiDisc = IsMultiDisc;
        var currentDisc = -1;
        var discTrackNumber = 0;

        for (var i = 0; i < Tracks.Count; i++)
        {
            var vm = Tracks[i];

            if (multiDisc && vm.Track.DiscNumber != currentDisc)
            {
                currentDisc = vm.Track.DiscNumber;
                discTrackNumber = 0;
            }

            discTrackNumber++;
            vm.EditIndex = discTrackNumber.ToString();
            vm.CanMoveUp = i > 0;
            vm.CanMoveDown = i < Tracks.Count - 1;
        }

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

        UpdateMoveability();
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

        UpdateMoveability();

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

        var toRename = Tracks
            .Where(vm => poolLookup.ContainsKey(vm.Track.MediaPoolId))
            .Select(vm =>
            {
                var root = poolLookup[vm.Track.MediaPoolId];
                var absPath = FileUtilities.ToAbsolutePath(root, vm.Track.FilePath);
                var ext = Path.GetExtension(vm.Track.FilePath);
                var expectedName = FileUtilities.FormatTrackFileName(vm.Track.Index, vm.Track.Name, ext);
                var expectedPath = Path.Combine(Path.GetDirectoryName(absPath)!, expectedName);
                return (vm, absPath, expectedPath, expectedName);
            })
            .Where(x => !string.Equals(x.absPath, x.expectedPath, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (toRename.Count == 0)
        {
            return;
        }

        if (_audioPlayService.PlayingTrackCollection?.CollectionId == album.CollectionId)
        {
            _audioPlayService.Stop();
        }

        var locked = new List<string>();
        foreach (var (_, absPath, _, _) in toRename)
        {
            try
            {
                await using var fs = File.Open(absPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            }
            catch
            {
                locked.Add(Path.GetFileName(absPath));
            }
        }

        if (locked.Count > 0)
        {
            var message =
                $"The following files are in use and cannot be renamed:\n{string.Join("\n", locked)}\n\nRename the remaining files?";
            var proceed = await ConfirmDialog.ShowAsync("Files In Use", message, "Rename Others");
            if (!proceed)
            {
                return;
            }
        }

        var newRelativePaths = new Dictionary<TrackId, string>();

        foreach (var (vm, absPath, expectedPath, _) in toRename)
        {
            if (locked.Contains(Path.GetFileName(absPath)))
            {
                continue;
            }

            try
            {
                File.Move(absPath, expectedPath);
            }
            catch (Exception ex)
            {
                await ConfirmDialog.ShowAsync("Rename Failed",
                    $"Could not rename '{Path.GetFileName(absPath)}': {ex.Message}", "OK");
                continue;
            }

            var poolRoot = poolLookup[vm.Track.MediaPoolId];
            var newRelative = FileUtilities.ToRelativePath(poolRoot, expectedPath);
            newRelativePaths[vm.Track.Id] = newRelative;
            vm.Track.FilePath = expectedPath;

            var oldSidecarPath = Path.Combine(
                Path.GetDirectoryName(absPath)!,
                FileTypes.MetadataStoreName,
                $"{Path.GetFileName(absPath)}.json");

            var newSidecarPath = Path.Combine(
                Path.GetDirectoryName(expectedPath)!,
                FileTypes.MetadataStoreName,
                $"{Path.GetFileName(expectedPath)}.json");

            if (File.Exists(oldSidecarPath))
            {
                try
                {
                    File.Move(oldSidecarPath, newSidecarPath);
                }
                catch
                {
                    // sidecar rename is non-fatal — audio file and DB are already correct
                }
            }
        }

        if (newRelativePaths.Count > 0)
        {
            await _trackIdentificationService.UpdateTrackFilePathsAsync(newRelativePaths);
            EditSession.RecaptureTrackState();
            _messageBus.Publish(new AlbumUpdatedEvent(album));
        }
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
                        vm.FingerprintTooltip = BuildFingerprintTooltip(result);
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

            var topReleases = _releaseMatcher.FindCandidateReleases(recordings, totalTracks);

            Models.ReleaseCandidate? winner;
            if (topReleases.Count == 0)
            {
                winner = null;
            }
            else
            {
                winner = await AlbumPickerDialog.ShowAsync(
                    topReleases,
                    EditSession.EditCollectionName,
                    EditSession.EditCollectionArtist,
                    EditSession.EditCollectionYear);
            }

            // Phase 2: assign every track to the winner where it appears in their candidate list.
            if (winner is not null)
            {
                foreach (var (vm, absPath) in trackPaths)
                {
                    if (!results.TryGetValue(absPath, out var r) || r.Recording is null)
                    {
                        continue;
                    }

                    var match = _releaseMatcher.FindAssignedRelease(r.Recording, winner);
                    if (match is not null)
                    {
                        vm.ChosenRelease = match;
                    }
                }
            }

            // Update track names from fingerprint results.
            foreach (var (vm, absPath) in trackPaths)
            {
                if (!results.TryGetValue(absPath, out var r) || r.Recording is null)
                {
                    continue;
                }

                if (vm.FingerprintStatus is TrackFingerprintStatus.Matched or TrackFingerprintStatus.LowConfidence)
                {
                    vm.EditName = r.Recording.Title;
                }
            }

            IReadOnlyList<string> releaseGroupGenres = [];
            if (winner is not null)
            {
                EditSession.EditCollectionName = winner.ReleaseName;
                EditSession.EditCollectionArtist = winner.ArtistName;

                var yearStr = await _trackIdentificationService
                    .GetFirstReleaseDateAsync(winner.MbReleaseGroupId, winner.MbReleaseId, ct);

                // GetFirstReleaseDateAsync fetches the release-group and caches genres there.
                releaseGroupGenres = _trackIdentificationService
                    .GetCachedReleaseGroupGenres(winner.MbReleaseGroupId);

                yearStr = _releaseMatcher.ResolveYear(yearStr, winner, recordings);

                if (yearStr.Length >= 4 && uint.TryParse(yearStr[..4], out var year))
                {
                    EditSession.EditCollectionYear = year.ToString();
                }

                EditSession.ProposedAlbumSidecar = new Models.AlbumSidecar
                {
                    MbReleaseGroupId = winner.MbReleaseGroupId,
                    MbReleaseId = winner.MbReleaseId,
                    ReleaseName = winner.ReleaseName,
                    ArtistName = winner.ArtistName,
                    ReleaseDate = winner.ReleaseDate,
                    OriginalReleaseDate = yearStr,
                    TotalTracks = winner.TotalTracks,
                    Genres = [..releaseGroupGenres]
                };
            }

            // Build ProposedSidecar for each identified track now that names and year are resolved.
            // Use the results dictionary (populated synchronously) rather than vm.FingerprintRecording
            // which is set via dispatcher.Post and may not have run yet.
            _ = uint.TryParse(EditSession.EditCollectionYear, out var ey) ? ey : 0u;
            foreach (var (vm, absPath) in trackPaths)
            {
                if (!results.TryGetValue(absPath, out var scanResult) || scanResult.Recording is null)
                {
                    continue;
                }

                var rec = scanResult.Recording;
                var resolvedGenres = _releaseMatcher.ResolveGenres(rec, releaseGroupGenres);

                vm.ProposedSidecar = new Models.TrackSidecar
                {
                    MbRecordingId = rec.MbRecordingId,
                    Title = vm.EditName,
                    TrackNumber = uint.TryParse(vm.EditIndex, out var tn) ? tn : (uint)rec.TrackNumber,
                    DiscNumber = vm.Track.DiscNumber > 0 ? (uint)vm.Track.DiscNumber : 1u,
                    Confidence = rec.Confidence,
                    FingerprintedAt = DateTimeOffset.UtcNow,
                    Genres = [..resolvedGenres]
                };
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

    private string BuildFingerprintTooltip(FileScanResult result)
    {
        return result.Status switch
        {
            FileScanStatus.Matched =>
                $"Identified with {result.Recording!.Confidence:P0} confidence",
            FileScanStatus.LowConfidence =>
                $"Matched with low confidence ({result.Recording!.Confidence:P0}, threshold is {_settings.MinimumConfidence:P0})",
            FileScanStatus.NoMatch =>
                result.FailureReason ?? "No match found in MusicBrainz",
            FileScanStatus.Failed =>
                result.FailureReason ?? "Fingerprinting failed",
            _ => string.Empty
        };
    }

    private void TrackCollectionChanged(MediaBrowserTrackCollectionChangedEvent e)
    {
        if (e.TrackCollection is not null and not Models.Album)
        {
            return;
        }

        if (e.TrackCollection is not null && e.TrackCollection.CollectionId == SelectedTrackCollection?.CollectionId)
        {
            if (e.TrackCollection.OrderedTracks.Count == Tracks.Count)
            {
                // Items unchanged — just re-sync selection in case the ListBox reset while hidden.
                _dispatcher.Post(
                    () => this.RaisePropertyChanged(nameof(SelectedItemIndex)),
                    DispatcherPriority.Background);
                return;
            }

            SelectedTrackCollection = e.TrackCollection;
            SyncCollectionHeader();
            UpdateCurrentAlbumViewModel();
            _trackSubscriptions.Clear();
            Tracks.Clear();
            Tracks.AddRange(e.TrackCollection.OrderedTracks.Cast<Models.AlbumTrack>().Select(CreateTrackViewModel));
            RebuildItems();
            // Restore selection after the ListBox has processed the new items.
            _selectedTrackIndex = -1;
            _dispatcher.Post(
                () => SelectedTrackIndex = _audioPlayService.PlayingTrackIndex,
                DispatcherPriority.Background);
            return;
        }

        // Exit edit mode when the collection changes.
        IsEditMode = false;

        SelectedTrackCollection = e.TrackCollection;
        _trackSubscriptions.Clear();
        Tracks.Clear();

        if (SelectedTrackCollection is not null)
        {
            Tracks.AddRange(
                SelectedTrackCollection.OrderedTracks.Cast<Models.AlbumTrack>().Select(CreateTrackViewModel));
            RebuildItems();
        }
        else
        {
            RebuildItems();
        }

        if (e.InitialTrackId.HasValue)
        {
            var trackId = e.InitialTrackId.Value;
            _dispatcher.Post(() =>
            {
                var trackIndex = Tracks
                    .Select((vm, i) => (vm, i))
                    .FirstOrDefault(x => x.vm.Track.Id == trackId).i;
                SelectedTrackIndex = trackIndex;
            }, DispatcherPriority.Background);
        }
        else
        {
            // Reset the backing field so the setter always fires PropertyChanged even when the
            // playing track index hasn't changed since the last visit (e.g. the user navigated
            // to a playlist and back — Tracks.Clear() reset the ListBox to -1 but left
            // _selectedTrackIndex at its old value, so a same-value set would be swallowed).
            _selectedTrackIndex = -1;
            _dispatcher.Post(
                () => SelectedTrackIndex = _audioPlayService.PlayingTrackIndex,
                DispatcherPriority.Background);
        }

        this.RaisePropertyChanged(nameof(SelectedTrackCollection));
        this.RaisePropertyChanged(nameof(CanEdit));
        this.RaisePropertyChanged(nameof(ShowEditButton));
        SyncCollectionHeader();
        UpdateCurrentAlbumViewModel();
    }

    private void SyncCollectionHeader()
    {
        CollectionName = SelectedTrackCollection?.Name ?? string.Empty;
        CollectionArtist = SelectedTrackCollection?.Artist ?? string.Empty;
        CollectionYear = SelectedTrackCollection?.Year ?? 0;
        CollectionArtworkPath = SelectedTrackCollection?.ArtworkPath;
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