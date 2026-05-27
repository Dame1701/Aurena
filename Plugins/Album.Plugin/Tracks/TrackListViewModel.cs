// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using System.Windows.Input;
using Album.Plugin.Albums;
using Album.Plugin.MediaScan;
using Album.Plugin.Events;
using Album.Plugin.Metadata;
using Audora.Core;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.Core.TypedIds;
using Audora.UI;
using Avalonia.Threading;
using DynamicData;
using ReactiveUI;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Tracks;

public class TrackListViewModel : ReactiveObject, IPluginDetailsViewModel
{
    private readonly ISidecarTagWriter _albumTagWriter;
    private readonly IAlbumFolderSyncService _folderSyncService;
    private readonly Func<Models.Album, AlbumGridItemViewModel> _albumViewModelFactory;
    private readonly IAudioPlayService _audioPlayService;
    private readonly IReadOnlyList<ITrackContextAction> _contextActions;
    private readonly IDispatcher _dispatcher;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly AcoustIdSettings _settings;
    private readonly ISidecarService _sidecarService;
    private readonly ITrackIdentificationService _trackIdentificationService;
    private string _collectionArtist = string.Empty;
    private string? _collectionArtworkPath;
    private string _collectionName = string.Empty;
    private uint _collectionYear;
    private AlbumGridItemViewModel? _currentAlbumViewModel;
    private CancellationTokenSource? _fingerprintCts;

    private bool _folderSyncPending;
    private bool _isEditMode;

    // Items list for UI binding — may include DiscGroupHeaderViewModel entries when multi-disc.
    private List<object> _items = [];
    private Models.AlbumSidecar? _originalAlbumSidecar;
    private string _originalArtist = string.Empty;
    private string _originalName = string.Empty;
    private List<(string FilePath, string Name, string Index)> _originalTrackState = [];
    private string _originalYear = string.Empty;
    private Models.AlbumSidecar? _proposedAlbumSidecarBacking;
    private int _selectedTrackIndex;
    private CompositeDisposable _trackEditSubscriptions = new();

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
        AcoustIdSettings settings)
    {
        _contextActions = contextActions.ToList();
        _albumViewModelFactory = albumViewModelFactory;
        _dispatcher = dispatcher;
        _messageBus = messageBus;
        _trackIdentificationService = trackIdentificationService;
        _mediaPoolService = mediaPoolService;
        _settings = settings;
        _sidecarService = sidecarService;
        _albumTagWriter = albumTagWriter;
        _folderSyncService = folderSyncService;

        _messageBus.Subscribe<MediaBrowserTrackCollectionChangedEvent>(TrackCollectionChanged)
            .BindToApplicationLifetime();
        _messageBus.Subscribe<TrackChangedEvent>(TrackChanged).BindToApplicationLifetime();
        _messageBus.Subscribe<AlbumUpdatedEvent>(OnAlbumUpdated).BindToApplicationLifetime();
        _messageBus.Subscribe<DeleteAlbumRequestEvent>(OnDeleteAlbumRequested).BindToApplicationLifetime();

        _audioPlayService = audioPlayService;

        BackToMainViewCommand = ReactiveCommand.Create(BackToAlbums);
        ItemDoubleClickedCommand = ReactiveCommand.Create<int>(ItemDoubleClicked);
        EditCommand = ReactiveCommand.CreateFromTask(EnterEditModeAsync);
        ExitEditCommand = ReactiveCommand.CreateFromTask(ExitEditAsync);
        var canSave = this.WhenAnyValue(x => x.HasUnsavedChanges);
        SaveSidecarsCommand = ReactiveCommand.CreateFromTask(SaveSidecarsAsync, canSave);
        RenumberCommand = ReactiveCommand.Create(RenumberAndUpdateMoveability);
        SortByFilenameCommand = ReactiveCommand.Create(SortByFilename);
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
                x => x.HasPendingSidecarChanges,
                (editMode, pending) => editMode && !pending));
        SyncFilenamesCommand = ReactiveCommand.CreateFromTask(
            SyncFilenamesAsync,
            this.WhenAnyValue(x => x.IsEditMode));
        SyncFolderNameCommand = ReactiveCommand.Create(SyncFolderName);
    }

    private Models.AlbumSidecar? _proposedAlbumSidecar
    {
        get => _proposedAlbumSidecarBacking;
        set
        {
            _proposedAlbumSidecarBacking = value;
            this.RaisePropertyChanged(nameof(HasAlbumSidecarChanges));
            this.RaisePropertyChanged(nameof(HasPendingSidecarChanges));
        }
    }

    public ICommand BackToMainViewCommand { get; }

    public ICommand ItemDoubleClickedCommand { get; }

    public ICommand EditCommand { get; }

    public ICommand ExitEditCommand { get; }

    public ICommand SaveSidecarsCommand { get; }

    public ICommand RenumberCommand { get; }

    public ICommand SortByFilenameCommand { get; }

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

    public bool HasAlbumSidecarChanges
    {
        get
        {
            if (_proposedAlbumSidecar is null)
            {
                return false;
            }

            var orig = _originalAlbumSidecar;
            if (orig is null)
            {
                return true;
            }

            return _proposedAlbumSidecar.ReleaseName != orig.ReleaseName
                   || _proposedAlbumSidecar.ArtistName != orig.ArtistName
                   || _proposedAlbumSidecar.ReleaseDate != orig.ReleaseDate
                   || _proposedAlbumSidecar.OriginalReleaseDate != orig.OriginalReleaseDate
                   || _proposedAlbumSidecar.MbReleaseGroupId != orig.MbReleaseGroupId
                   || _proposedAlbumSidecar.MbReleaseId != orig.MbReleaseId
                   || _proposedAlbumSidecar.TotalTracks != orig.TotalTracks
                   || !_proposedAlbumSidecar.Genres.SequenceEqual(orig.Genres, StringComparer.OrdinalIgnoreCase);
        }
    }

    public bool HasPendingSidecarChanges => HasAlbumSidecarChanges || Tracks.Any(vm => vm.HasSidecarChanges);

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
        get => TrackIndexToItemIndex(_selectedTrackIndex);
        set
        {
            var trackIndex = ItemIndexToTrackIndex(value);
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
        get => _collectionName;
        private set => this.RaiseAndSetIfChanged(ref _collectionName, value);
    }

    public string CollectionArtist
    {
        get => _collectionArtist;
        private set => this.RaiseAndSetIfChanged(ref _collectionArtist, value);
    }

    public uint CollectionYear
    {
        get => _collectionYear;
        private set => this.RaiseAndSetIfChanged(ref _collectionYear, value);
    }

    public string? CollectionArtworkPath
    {
        get => _collectionArtworkPath;
        private set => this.RaiseAndSetIfChanged(ref _collectionArtworkPath, value);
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
            this.RaisePropertyChanged(nameof(IsNotEditMode));
            this.RaisePropertyChanged(nameof(ShowEditButton));
        }
    }

    public bool IsNotEditMode => !_isEditMode;

    public bool CanEdit => SelectedTrackCollection?.IsEditable ?? false;

    public bool ShowEditButton => CanEdit && !_isEditMode;

    public bool HasUnsavedChanges
    {
        get
        {
            if (!_isEditMode)
            {
                return false;
            }

            if (EditCollectionName != _originalName)
            {
                return true;
            }

            if (EditCollectionArtist != _originalArtist)
            {
                return true;
            }

            if (EditCollectionYear != _originalYear)
            {
                return true;
            }

            if (Tracks.Count != _originalTrackState.Count)
            {
                return true;
            }

            for (var i = 0; i < Tracks.Count; i++)
            {
                var orig = _originalTrackState[i];
                if (Tracks[i].Track.FilePath != orig.FilePath)
                {
                    return true;
                }

                if (Tracks[i].EditName != orig.Name)
                {
                    return true;
                }

                if (Tracks[i].EditIndex != orig.Index)
                {
                    return true;
                }
            }

            if (Tracks.Any(vm => vm.ProposedSidecar is not null))
            {
                return true;
            }

            if (_proposedAlbumSidecar is not null)
            {
                return true;
            }

            if (_folderSyncPending)
            {
                return true;
            }

            return false;
        }
    }

    public string EditCollectionName
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasUnsavedChanges));
            SyncCollectionFieldsToSidecars();
        }
    } = string.Empty;

    public string EditCollectionArtist
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasUnsavedChanges));
            SyncCollectionFieldsToSidecars();
        }
    } = string.Empty;

    public string EditCollectionYear
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasUnsavedChanges));
            SyncCollectionFieldsToSidecars();
        }
    } = string.Empty;

    private bool IsMultiDisc =>
        Tracks.Select(vm => vm.Track.DiscNumber).Distinct().Count(d => d > 0) > 1;

    private void RebuildItems()
    {
        var newItems = new List<object>(Tracks.Count + 4);

        if (IsMultiDisc)
        {
            var currentDisc = -1;
            foreach (var vm in Tracks)
            {
                if (vm.Track.DiscNumber != currentDisc)
                {
                    currentDisc = vm.Track.DiscNumber;
                    newItems.Add(new DiscGroupHeaderViewModel(currentDisc));
                }

                newItems.Add(vm);
            }
        }
        else
        {
            newItems.AddRange(Tracks);
        }

        _items = newItems;
        this.RaisePropertyChanged(nameof(Items));
    }

    private int TrackIndexToItemIndex(int trackIndex)
    {
        var trackCount = 0;
        for (var i = 0; i < Items.Count; i++)
        {
            if (Items[i] is TrackViewModel)
            {
                if (trackCount == trackIndex)
                {
                    return i;
                }

                trackCount++;
            }
        }

        return -1;
    }

    private int ItemIndexToTrackIndex(int itemIndex)
    {
        if (itemIndex < 0 || itemIndex >= Items.Count)
        {
            return -1;
        }

        if (Items[itemIndex] is not TrackViewModel)
        {
            return -1;
        }

        var trackCount = 0;
        for (var i = 0; i < itemIndex; i++)
        {
            if (Items[i] is TrackViewModel)
            {
                trackCount++;
            }
        }

        return trackCount;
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
        return vm;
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
        this.RaisePropertyChanged(nameof(HasUnsavedChanges));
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
        this.RaisePropertyChanged(nameof(HasUnsavedChanges));
    }

    private void UpdateMoveability()
    {
        for (var i = 0; i < Tracks.Count; i++)
        {
            Tracks[i].CanMoveUp = i > 0;
            Tracks[i].CanMoveDown = i < Tracks.Count - 1;
        }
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

        this.RaisePropertyChanged(nameof(HasUnsavedChanges));
    }

    private void SortByFilename()
    {
        var sorted = Tracks
            .OrderBy(vm => Path.GetFileName(vm.Track.FilePath), StringComparer.OrdinalIgnoreCase)
            .ToList();

        Tracks.Clear();
        Tracks.AddRange(sorted);
        UpdateMoveability();
        RebuildItems();
        this.RaisePropertyChanged(nameof(HasUnsavedChanges));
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
            _originalAlbumSidecar,
            _proposedAlbumSidecar,
            sidecar =>
            {
                _originalAlbumSidecar = sidecar.Clone();
                EditCollectionName = sidecar.ReleaseName;
                EditCollectionArtist = sidecar.ArtistName;
                var yearStr = sidecar.ReleaseDate;
                if (yearStr.Length >= 4 && uint.TryParse(yearStr[..4], out var y))
                {
                    EditCollectionYear = y.ToString();
                }

                _proposedAlbumSidecar = sidecar.Clone();
            },
            () => ActiveAlbumSidecarEditor = null);
    }

    private async Task WriteTagsFromSidecarsAsync()
    {
        var pools = await _mediaPoolService.GetAllAsync();
        var poolLookup = pools.ToDictionary(p => p.Id, p => p.RootPath);

        var workItems = Tracks
            .Where(vm => vm.Track.MediaPoolId is not null && poolLookup.ContainsKey(vm.Track.MediaPoolId.Value))
            .Select(vm => (
                AbsPath: Path.Combine(poolLookup[vm.Track.MediaPoolId!.Value], vm.Track.FilePath),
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

        var albumSidecar = _proposedAlbumSidecar ?? _originalAlbumSidecar;

        var dbSnapshots = Tracks
            .Where(vm => vm.Track.MediaPoolId is not null && poolLookup.ContainsKey(vm.Track.MediaPoolId.Value))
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

        _folderSyncPending = false;
        FolderSyncRequired = false;

        EditCollectionName = SelectedTrackCollection.Name;
        EditCollectionArtist = SelectedTrackCollection.Artist;
        EditCollectionYear = SelectedTrackCollection.Year > 0 ? SelectedTrackCollection.Year.ToString() : string.Empty;

        _originalAlbumSidecar = null;
        _proposedAlbumSidecar = null;

        foreach (var vm in Tracks)
        {
            vm.ResetEditFields();
            vm.IsEditMode = true;
            vm.OriginalSidecar = null;
            vm.ProposedSidecar = null;
        }

        _originalName = EditCollectionName;
        _originalArtist = EditCollectionArtist;
        _originalYear = EditCollectionYear;
        _originalTrackState = Tracks
            .Select(vm => (vm.Track.FilePath, vm.Track.Name, vm.Track.Index.ToString()))
            .ToList();

        _trackEditSubscriptions.Dispose();
        _trackEditSubscriptions = new CompositeDisposable();
        foreach (var vm in Tracks)
        {
            SubscribeToTrackEdits(vm);
        }

        UpdateMoveability();
        IsEditMode = true;

        // Load sidecars in the background — edit mode is already active so the UI is responsive.
        var pools = await _mediaPoolService.GetAllAsync();
        var poolLookup = pools.ToDictionary(p => p.Id, p => p.RootPath);

        await Task.WhenAll(Tracks.Select(async vm =>
        {
            if (vm.Track.MediaPoolId is null ||
                !poolLookup.TryGetValue(vm.Track.MediaPoolId.Value, out var root))
            {
                return;
            }

            vm.OriginalSidecar = await _sidecarService.ReadAsync(Path.Combine(root, vm.Track.FilePath));
        }));

        var firstPooled = Tracks.FirstOrDefault(vm =>
            vm.Track.MediaPoolId is not null && poolLookup.ContainsKey(vm.Track.MediaPoolId.Value));
        if (firstPooled is not null)
        {
            var absPath = Path.Combine(poolLookup[firstPooled.Track.MediaPoolId!.Value], firstPooled.Track.FilePath);
            var albumDir = Path.GetDirectoryName(absPath);
            if (albumDir is not null)
            {
                _originalAlbumSidecar = await _sidecarService.ReadAlbumAsync(albumDir);
            }
        }

        if (SelectedTrackCollection is Models.Album syncCheckAlbum && syncCheckAlbum.MediaPool is not null)
        {
            var poolRoot = syncCheckAlbum.MediaPool.RootPath;
            var artistFolder = FileUtilities.SanitizeFileName(syncCheckAlbum.Artist, "Unknown Artist");
            var albumFolder = FileUtilities.SanitizeFileName(syncCheckAlbum.Name, "Unknown Album");
            var expectedDir = Path.Combine(poolRoot, artistFolder, albumFolder);
            var actualDir = syncCheckAlbum.DirectoryPath;
            FolderSyncRequired = !string.IsNullOrEmpty(actualDir)
                && !string.Equals(actualDir, expectedDir, StringComparison.OrdinalIgnoreCase);
        }
    }

    private async Task ExitEditAsync()
    {
        if (HasUnsavedChanges)
        {
            var leave = await UnsavedChangesDialog.ShowAsync();
            if (!leave)
            {
                return;
            }
        }

        CancelFingerprint();
        _folderSyncPending = false;
        FolderSyncRequired = false;
        ActiveAlbumSidecarEditor = null;
        _originalAlbumSidecar = null;
        _proposedAlbumSidecar = null;
        _trackEditSubscriptions.Dispose();
        _trackEditSubscriptions = new CompositeDisposable();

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

    private void SubscribeToTrackEdits(TrackViewModel vm)
    {
        vm.WhenAnyValue(t => t.EditName)
            .Subscribe(name =>
            {
                this.RaisePropertyChanged(nameof(HasUnsavedChanges));
                var src = vm.ProposedSidecar ?? vm.OriginalSidecar;
                if (src is null)
                {
                    return;
                }

                var updated = src.Clone();
                updated.Title = name;
                vm.ProposedSidecar = updated;
            })
            .DisposeWith(_trackEditSubscriptions);
        vm.WhenAnyValue(t => t.EditIndex)
            .Subscribe(idx =>
            {
                this.RaisePropertyChanged(nameof(HasUnsavedChanges));
                var src = vm.ProposedSidecar ?? vm.OriginalSidecar;
                if (src is null || !uint.TryParse(idx, out var tn))
                {
                    return;
                }

                var updated = src.Clone();
                updated.TrackNumber = tn;
                vm.ProposedSidecar = updated;
            })
            .DisposeWith(_trackEditSubscriptions);
        vm.WhenAnyValue(t => t.ProposedSidecar)
            .Subscribe(_ =>
            {
                this.RaisePropertyChanged(nameof(HasUnsavedChanges));
                this.RaisePropertyChanged(nameof(HasPendingSidecarChanges));
            })
            .DisposeWith(_trackEditSubscriptions);
        vm.WhenAnyValue(t => t.OriginalSidecar)
            .Subscribe(_ => this.RaisePropertyChanged(nameof(HasPendingSidecarChanges)))
            .DisposeWith(_trackEditSubscriptions);
    }

    private void SyncCollectionFieldsToSidecars()
    {
        if (!IsEditMode)
        {
            return;
        }

        var src = _proposedAlbumSidecar ?? _originalAlbumSidecar;
        if (src is null)
        {
            return;
        }

        var parsedYear = uint.TryParse(EditCollectionYear, out var yr) ? yr : 0u;
        var updated = src.Clone();
        updated.ReleaseName = EditCollectionName;
        updated.ArtistName = EditCollectionArtist;
        if (parsedYear > 0)
        {
            updated.ReleaseDate = parsedYear.ToString();
        }

        _proposedAlbumSidecar = updated;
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

        var parsedYear = uint.TryParse(EditCollectionYear, out var yr) ? yr : SelectedTrackCollection.Year;
        var collectionName = EditCollectionName;
        var collectionArtist = EditCollectionArtist;

        // Snapshot VM state before the rebuild clears the track list.
        var snapshots = Tracks.Select(vm => (
            vm.Track.Id,
            vm.Track.MediaPoolId,
            vm.Track.FilePath,
            vm.Track.DiscNumber,
            vm.EditName,
            vm.EditIndex,
            Sidecar: vm.ProposedSidecar ?? vm.OriginalSidecar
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
        }

        var updated = Tracks.ToList();
        Tracks.Clear();
        Tracks.AddRange(updated.Select(vm => CreateTrackViewModel(vm.Track)));
        RebuildItems();
        SyncCollectionHeader();
        if (SelectedTrackCollection is Models.Album savedAlbum)
        {
            _messageBus.Publish(new AlbumUpdatedEvent(savedAlbum));
        }

        _trackEditSubscriptions.Dispose();
        _trackEditSubscriptions = new CompositeDisposable();

        foreach (var vm in Tracks)
        {
            vm.ResetEditFields();
            vm.IsEditMode = true;
        }

        UpdateMoveability();

        // Capture originals before resetting the baseline — needed for the folder sync check below.
        var preSaveOriginalName = _originalName;
        var preSaveOriginalArtist = _originalArtist;

        // Reset the baseline so HasUnsavedChanges is false after the save.
        _originalName = collectionName;
        _originalArtist = collectionArtist;
        _originalYear = parsedYear > 0 ? parsedYear.ToString() : string.Empty;
        _originalTrackState = Tracks
            .Select(vm => (vm.Track.FilePath, vm.Track.Name, vm.Track.Index.ToString()))
            .ToList();

        // Wire up subscriptions while OriginalSidecar is still null so the initial
        // WhenAnyValue emission is a no-op (same pattern as EnterEditModeAsync).
        foreach (var vm in Tracks)
        {
            SubscribeToTrackEdits(vm);
        }

        var pools = await _mediaPoolService.GetAllAsync();
        var poolLookup = pools.ToDictionary(p => p.Id, p => p.RootPath);

        var writtenSnapshots = snapshots
            .Where(s => s.Sidecar is not null
                        && s.MediaPoolId is not null
                        && poolLookup.ContainsKey(s.MediaPoolId.Value))
            .ToList();

        // Pre-compute folder move eligibility before opening the dialog.
        var albumForSync = SelectedTrackCollection as Models.Album;
        var nameOrArtistChanged = collectionName != preSaveOriginalName || collectionArtist != preSaveOriginalArtist;
        var fileCount = 0;
        if (albumForSync is not null && (nameOrArtistChanged || _folderSyncPending))
        {
            var dir = albumForSync.DirectoryPath;
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
            {
                fileCount = Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Count();
            }
        }

        var hasFolderMove = albumForSync is not null && (nameOrArtistChanged || _folderSyncPending) && fileCount > 0;
        if (hasFolderMove && _audioPlayService.PlayingTrackCollection?.CollectionId == albumForSync!.CollectionId)
        {
            _audioPlayService.Stop();
        }

        IReadOnlyDictionary<TrackId, string>? newRelativePaths = null;

        await SaveAlbumProgressDialog.ShowAsync(hasFolderMove, async reporter =>
        {
            // Stage 1: Write metadata sidecars.
            reporter.BeginStage(SaveAlbumStage.WritingMetadata);

            await Task.WhenAll(writtenSnapshots.Select(s =>
            {
                var absPath = Path.Combine(poolLookup[s.MediaPoolId!.Value], s.FilePath);
                var toWrite = new Models.TrackSidecar
                {
                    MbRecordingId = s.Sidecar!.MbRecordingId,
                    Title = s.EditName,
                    TrackNumber = uint.TryParse(s.EditIndex, out var tn) ? tn : s.Sidecar.TrackNumber,
                    DiscNumber = s.Sidecar.DiscNumber,
                    Confidence = s.Sidecar.Confidence,
                    FingerprintedAt = s.Sidecar.FingerprintedAt,
                    Genres = s.Sidecar.Genres
                };
                return _sidecarService.WriteAsync(absPath, toWrite);
            }));

            var firstPooled = snapshots.FirstOrDefault(s =>
                s.MediaPoolId is not null && poolLookup.ContainsKey(s.MediaPoolId.Value));
            if (firstPooled != default)
            {
                var absFirst = Path.Combine(poolLookup[firstPooled.MediaPoolId!.Value], firstPooled.FilePath);
                var albumDir = Path.GetDirectoryName(absFirst);
                if (albumDir is not null)
                {
                    var albumSidecarToWrite = _proposedAlbumSidecar?.Clone()
                                              ?? _originalAlbumSidecar?.Clone()
                                              ?? new Models.AlbumSidecar();

                    albumSidecarToWrite.ReleaseName = collectionName;
                    albumSidecarToWrite.ArtistName = collectionArtist;
                    if (parsedYear > 0)
                    {
                        albumSidecarToWrite.ReleaseDate = parsedYear.ToString();
                    }

                    await _sidecarService.WriteAlbumAsync(albumDir, albumSidecarToWrite);
                    _originalAlbumSidecar = albumSidecarToWrite;
                    _proposedAlbumSidecar = null;
                }
            }

            reporter.CompleteStage(SaveAlbumStage.WritingMetadata);

            // Stage 2: Move files to new folder (only when name or artist changed).
            AlbumFolderSyncResult? syncResult = null;
            if (hasFolderMove)
            {
                reporter.BeginStage(SaveAlbumStage.MovingFiles);

                var moveProgress = new Progress<(int Current, string FileName)>(p =>
                    reporter.ReportMoveProgress(p.Current, fileCount, p.FileName));

                syncResult = await _folderSyncService.SyncFolderAsync(
                    albumForSync!, collectionArtist, collectionName, moveProgress, CancellationToken.None);

                if (syncResult.Error is not null)
                {
                    reporter.FailStage(SaveAlbumStage.MovingFiles, syncResult.Error);
                    return;
                }

                if (syncResult.Moved && syncResult.NewDirectory is not null)
                {
                    newRelativePaths = syncResult.NewRelativePaths;
                    foreach (var track in albumForSync!.Tracks)
                    {
                        if (newRelativePaths is not null && newRelativePaths.TryGetValue(track.Id, out var rel))
                        {
                            track.FilePath = Path.Combine(albumForSync.MediaPool!.RootPath, rel);
                        }
                    }

                    poolLookup = (await _mediaPoolService.GetAllAsync())
                        .ToDictionary(p => p.Id, p => p.RootPath);
                }

                reporter.CompleteStage(SaveAlbumStage.MovingFiles);
            }

            // Stage 3: Persist changes to the database.
            reporter.BeginStage(SaveAlbumStage.UpdatingDatabase);

            if (SelectedTrackCollection is Models.Album albumDb)
            {
                var allPaths = writtenSnapshots
                    .Select(s =>
                    {
                        var root = poolLookup[s.MediaPoolId!.Value];
                        if (newRelativePaths is not null && newRelativePaths.TryGetValue(s.Id, out var rel))
                        {
                            return Path.Combine(root, rel);
                        }

                        return Path.Combine(root, s.FilePath);
                    })
                    .ToList();

                await _trackIdentificationService.UpdateAlbumDetailsAsync(
                    albumDb.Id, collectionName, collectionArtist, parsedYear, allPaths);

                await Task.WhenAll(snapshots.Select(s =>
                {
                    var index = int.TryParse(s.EditIndex, out var i) ? i : 0;
                    return _trackIdentificationService.UpdateTrackDetailsAsync(
                        s.Id, s.EditName, index, s.DiscNumber);
                }));

                if (newRelativePaths is not null)
                {
                    await _trackIdentificationService.UpdateTrackFilePathsAsync(newRelativePaths);
                }
            }

            reporter.CompleteStage(SaveAlbumStage.UpdatingDatabase);

            // Stage 4: Queue old folder for deletion (ignored if delete fails — relaunch sweep cleans up).
            if (hasFolderMove && syncResult?.OldDirectory is not null)
            {
                reporter.BeginStage(SaveAlbumStage.RemovingOldFolder);
                await _folderSyncService.QueueFolderDeletionAsync(syncResult.OldDirectory);
                reporter.CompleteStage(SaveAlbumStage.RemovingOldFolder);
            }
        });

        _folderSyncPending = false;
        FolderSyncRequired = false;

        // Re-snapshot the baseline now that paths may have changed due to a folder move.
        _originalTrackState = Tracks
            .Select(vm => (vm.Track.FilePath, vm.Track.Name, vm.Track.Index.ToString()))
            .ToList();

        // Reload sidecars from disk — they now reflect the just-written data.
        await Task.WhenAll(Tracks.Select(async vm =>
        {
            if (vm.Track.MediaPoolId is null ||
                !poolLookup.TryGetValue(vm.Track.MediaPoolId.Value, out var root))
            {
                return;
            }

            vm.OriginalSidecar = await _sidecarService.ReadAsync(Path.Combine(root, vm.Track.FilePath));
            vm.ProposedSidecar = null;
        }));
    }

    private void SyncFolderName()
    {
        _folderSyncPending = true;
        FolderSyncRequired = false;
        this.RaisePropertyChanged(nameof(HasUnsavedChanges));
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
            .Where(vm =>
                vm.Track.MediaPoolId is not null &&
                poolLookup.ContainsKey(vm.Track.MediaPoolId.Value))
            .Select(vm =>
            {
                var root = poolLookup[vm.Track.MediaPoolId!.Value];
                var absPath = Path.Combine(root, vm.Track.FilePath);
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
            var message = $"The following files are in use and cannot be renamed:\n{string.Join("\n", locked)}\n\nRename the remaining files?";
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

            var poolRoot = poolLookup[vm.Track.MediaPoolId!.Value];
            var newRelative = Path.GetRelativePath(poolRoot, expectedPath);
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
            _originalTrackState = Tracks
                .Select(vm => (vm.Track.FilePath, vm.Track.Name, vm.Track.Index.ToString()))
                .ToList();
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

                if (vm.Track.MediaPoolId is null ||
                    !poolLookup.TryGetValue(vm.Track.MediaPoolId.Value, out var root))
                {
                    vm.FingerprintStatus = TrackFingerprintStatus.Failed;
                    vm.FingerprintTooltip = "Track has no associated media pool";
                    continue;
                }

                vm.IsFingerprintScanning = true;
                vm.IsScanRunning = true;
                trackPaths.Add((vm, Path.Combine(root, vm.Track.FilePath)));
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

            // Build coverage: how many tracks each release ID appears in.
            static Dictionary<string, (int TrackCount, Models.ReleaseCandidate Candidate)> BuildCoverage(
                IReadOnlyList<(TrackViewModel Vm, string AbsPath)> tracks,
                ConcurrentDictionary<string, FileScanResult> scanResults)
            {
                var coverage = new Dictionary<string, (int TrackCount, Models.ReleaseCandidate Candidate)>();
                foreach (var (_, absPath) in tracks)
                {
                    if (!scanResults.TryGetValue(absPath, out var r) || r.Recording is null)
                    {
                        continue;
                    }

                    var seen = new HashSet<string>();
                    foreach (var c in r.Recording.ReleaseCandidates)
                    {
                        if (!seen.Add(c.MbReleaseId))
                        {
                            continue;
                        }

                        coverage[c.MbReleaseId] = coverage.TryGetValue(c.MbReleaseId, out var e)
                            ? (e.TrackCount + 1, e.Candidate)
                            : (1, c);
                    }
                }

                return coverage;
            }

            // Phase 1: find all releases covering at least 80% of tracks.
            var coverage = BuildCoverage(trackPaths, results);
            var threshold = (int)Math.Ceiling(totalTracks * 0.8);
            var topReleases = coverage.Values
                .Where(v => v.TrackCount >= threshold)
                .OrderByDescending(v => v.TrackCount)
                .ThenByDescending(v => v.Candidate.TotalTracks == totalTracks ? 1 : 0)
                .Select(v => v.Candidate)
                .DistinctBy(c =>
                {
                    var year = c.ReleaseDate.Length >= 4 ? c.ReleaseDate[..4] : c.ReleaseDate;
                    return (c.ReleaseName, c.ArtistName, year);
                })
                .ToList();

            Models.ReleaseCandidate? winner;
            if (topReleases.Count == 0)
            {
                winner = null;
            }
            else
            {
                winner = await AlbumPickerDialog.ShowAsync(
                    topReleases,
                    EditCollectionName,
                    EditCollectionArtist,
                    EditCollectionYear);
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

                    var match = r.Recording.ReleaseCandidates
                        .FirstOrDefault(c => c.MbReleaseId == winner.MbReleaseId);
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
                EditCollectionName = winner.ReleaseName;
                EditCollectionArtist = winner.ArtistName;

                var yearStr = await _trackIdentificationService
                    .GetFirstReleaseDateAsync(winner.MbReleaseGroupId, winner.MbReleaseId, ct);

                // GetFirstReleaseDateAsync fetches the release-group and caches genres there.
                releaseGroupGenres = _trackIdentificationService
                    .GetCachedReleaseGroupGenres(winner.MbReleaseGroupId);

                if (yearStr.Length < 4)
                {
                    yearStr = results.Values
                                  .SelectMany(r => r.Recording?.ReleaseCandidates ?? [])
                                  .Where(rc => string.IsNullOrEmpty(winner.MbReleaseGroupId)
                                               || rc.MbReleaseGroupId == winner.MbReleaseGroupId)
                                  .Select(rc => rc.ReleaseDate)
                                  .Where(d => d.Length >= 4)
                                  .OrderBy(d => d)
                                  .FirstOrDefault()
                              ?? winner.ReleaseDate;
                }

                if (yearStr.Length >= 4 && uint.TryParse(yearStr[..4], out var year))
                {
                    EditCollectionYear = year.ToString();
                }

                _proposedAlbumSidecar = new Models.AlbumSidecar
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
            var resolvedYear = uint.TryParse(EditCollectionYear, out var ey) ? ey : 0u;
            foreach (var (vm, absPath) in trackPaths)
            {
                if (!results.TryGetValue(absPath, out var scanResult) || scanResult.Recording is null)
                {
                    continue;
                }

                var rec = scanResult.Recording;

                // Prefer recording-level genres from MB; fall back to release-group genres
                // (which are much better populated) when the recording has none.
                var resolvedGenres = rec.Genres.Count > 0 ? [..rec.Genres]
                    : releaseGroupGenres.Count > 0 ? [..releaseGroupGenres]
                    : (List<string>)[];

                vm.ProposedSidecar = new Models.TrackSidecar
                {
                    MbRecordingId = rec.MbRecordingId,
                    Title = vm.EditName,
                    TrackNumber = uint.TryParse(vm.EditIndex, out var tn) ? tn : (uint)rec.TrackNumber,
                    DiscNumber = vm.Track.DiscNumber > 0 ? (uint)vm.Track.DiscNumber : 1u,
                    Confidence = rec.Confidence,
                    FingerprintedAt = DateTimeOffset.UtcNow,
                    Genres = resolvedGenres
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