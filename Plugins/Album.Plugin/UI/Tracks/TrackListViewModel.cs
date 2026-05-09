// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using System.Windows.Input;
using Album.Plugin.Events;
using Album.Plugin.UI.Albums;
using Audora.Core;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.UI;
using Avalonia.Threading;
using DynamicData;
using ReactiveUI;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.UI.Tracks;

public class TrackListViewModel : ReactiveObject, IPluginDetailsViewModel
{
    private readonly Func<Models.Album, AlbumGridItemViewModel> _albumViewModelFactory;
    private readonly IAudioPlayService _audioPlayService;
    private readonly IReadOnlyList<ITrackContextAction> _contextActions;
    private readonly IDispatcher _dispatcher;
    private readonly IMemoryMessageBus _messageBus;
    private string _collectionArtist = string.Empty;
    private string? _collectionArtworkPath;
    private string _collectionName = string.Empty;
    private uint _collectionYear;
    private AlbumGridItemViewModel? _currentAlbumViewModel;

    private bool _isEditMode;

    // Items list for UI binding — may include DiscGroupHeaderViewModel entries when multi-disc.
    private List<object> _items = [];
    private string _originalArtist = string.Empty;
    private string _originalName = string.Empty;
    private List<(string FilePath, string Name, string Index)> _originalTrackState = [];
    private string _originalYear = string.Empty;
    private int _selectedTrackIndex;
    private CompositeDisposable _trackEditSubscriptions = new();

    public TrackListViewModel(
        IMemoryMessageBus messageBus,
        IAudioPlayService audioPlayService,
        IDispatcher dispatcher,
        IEnumerable<ITrackContextAction> contextActions,
        Func<Models.Album, AlbumGridItemViewModel> albumViewModelFactory)
    {
        _contextActions = contextActions.ToList();
        _albumViewModelFactory = albumViewModelFactory;
        _dispatcher = dispatcher;
        _messageBus = messageBus;

        _messageBus.Subscribe<MediaBrowserTrackCollectionChangedEvent>(TrackCollectionChanged)
            .BindToApplicationLifetime();
        _messageBus.Subscribe<TrackChangedEvent>(TrackChanged).BindToApplicationLifetime();
        _messageBus.Subscribe<AlbumUpdatedEvent>(OnAlbumUpdated).BindToApplicationLifetime();

        _audioPlayService = audioPlayService;

        BackToMainViewCommand = ReactiveCommand.Create(BackToAlbums);
        ItemDoubleClickedCommand = ReactiveCommand.Create<int>(ItemDoubleClicked);
        EditCommand = ReactiveCommand.Create(EnterEditMode);
        CancelEditCommand = ReactiveCommand.Create(CancelEdit);
        var canSave = this.WhenAnyValue(x => x.HasUnsavedChanges);
        SaveTagsCommand = ReactiveCommand.Create(SaveTags, canSave);
        RenumberCommand = ReactiveCommand.Create(RenumberAndUpdateMoveability);
        SortByFilenameCommand = ReactiveCommand.Create(SortByFilename);
    }

    public ICommand BackToMainViewCommand { get; }

    public ICommand ItemDoubleClickedCommand { get; }

    public ICommand EditCommand { get; }

    public ICommand CancelEditCommand { get; }

    public ICommand SaveTagsCommand { get; }

    public ICommand RenumberCommand { get; }

    public ICommand SortByFilenameCommand { get; }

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
        }
    } = string.Empty;

    public string EditCollectionArtist
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasUnsavedChanges));
        }
    } = string.Empty;

    public string EditCollectionYear
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasUnsavedChanges));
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

    private void ItemDoubleClicked(int selectedTrackIndex)
    {
        if (SelectedTrackCollection is null)
        {
            return;
        }

        _messageBus.Publish(new MediaEngineTrackChangedEvent(SelectedTrackCollection, selectedTrackIndex));
    }

    private void EnterEditMode()
    {
        if (SelectedTrackCollection is null)
        {
            return;
        }

        EditCollectionName = SelectedTrackCollection.Name;
        EditCollectionArtist = SelectedTrackCollection.Artist;
        EditCollectionYear = SelectedTrackCollection.Year > 0 ? SelectedTrackCollection.Year.ToString() : string.Empty;

        foreach (var vm in Tracks)
        {
            vm.ResetEditFields();
            vm.IsEditMode = true;
        }

        _originalName = EditCollectionName;
        _originalArtist = EditCollectionArtist;
        _originalYear = EditCollectionYear;
        _originalTrackState = Tracks
            .Select(vm => (vm.Track.FilePath, vm.Track.Name ?? string.Empty, vm.Track.Index.ToString()))
            .ToList();

        _trackEditSubscriptions.Dispose();
        _trackEditSubscriptions = new CompositeDisposable();
        foreach (var vm in Tracks)
        {
            vm.WhenAnyValue(t => t.EditName)
                .Subscribe(_ => this.RaisePropertyChanged(nameof(HasUnsavedChanges)))
                .DisposeWith(_trackEditSubscriptions);
            vm.WhenAnyValue(t => t.EditIndex)
                .Subscribe(_ => this.RaisePropertyChanged(nameof(HasUnsavedChanges)))
                .DisposeWith(_trackEditSubscriptions);
        }

        UpdateMoveability();
        IsEditMode = true;
    }

    private void CancelEdit()
    {
        _trackEditSubscriptions.Dispose();
        _trackEditSubscriptions = new CompositeDisposable();

        foreach (var vm in Tracks)
        {
            vm.IsEditMode = false;
        }

        IsEditMode = false;
    }

    private void SaveTags()
    {
        if (SelectedTrackCollection is null)
        {
            return;
        }

        var updates = Tracks
            .Select(vm => new TrackTagUpdate(
                vm.Track.FilePath,
                vm.EditName,
                int.TryParse(vm.EditIndex, out var idx) ? idx : vm.Track.Index))
            .ToList();

        var parsedYear = uint.TryParse(EditCollectionYear, out var yr) ? yr : SelectedTrackCollection.Year;

        _messageBus.Publish(new SaveTrackTagsRequestedEvent(
            SelectedTrackCollection,
            EditCollectionName,
            EditCollectionArtist,
            parsedYear,
            updates));

        // Update in-memory model so the view reflects the changes immediately.
        SelectedTrackCollection.Name = EditCollectionName;
        SelectedTrackCollection.Artist = EditCollectionArtist;
        SelectedTrackCollection.Year = parsedYear;
        foreach (var vm in Tracks)
        {
            vm.Track.Name = vm.EditName;
            if (int.TryParse(vm.EditIndex, out var idx))
            {
                vm.Track.Index = idx;
            }
        }

        // Rebuild the track list so TextBlocks pick up the updated Track properties.
        var updated = Tracks.ToList();
        Tracks.Clear();
        Tracks.AddRange(updated.Select(vm => CreateTrackViewModel(vm.Track)));
        RebuildItems();

        SyncCollectionHeader();

        _trackEditSubscriptions.Dispose();
        _trackEditSubscriptions = new CompositeDisposable();
        IsEditMode = false;
    }

    private void TrackCollectionChanged(MediaBrowserTrackCollectionChangedEvent e)
    {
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
            AutoFixTrackNumbersIfNeeded();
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

    private void AutoFixTrackNumbersIfNeeded()
    {
        if (SelectedTrackCollection is null || !SelectedTrackCollection.IsEditable)
        {
            return;
        }

        var hasBrokenNumbers = Tracks.Any(vm => vm.Track.Index <= 0)
                               || Tracks
                                   .GroupBy(vm => (vm.Track.DiscNumber, vm.Track.Index))
                                   .Any(g => g.Count() > 1);

        if (!hasBrokenNumbers)
        {
            return;
        }

        // Renumber in display order, resetting to 1 at each disc boundary.
        var multiDisc = IsMultiDisc;
        var currentDisc = -1;
        var discTrackNumber = 0;

        for (var i = 0; i < Tracks.Count; i++)
        {
            if (multiDisc && Tracks[i].Track.DiscNumber != currentDisc)
            {
                currentDisc = Tracks[i].Track.DiscNumber;
                discTrackNumber = 0;
            }

            discTrackNumber++;
            Tracks[i].Track.Index = discTrackNumber;
        }

        var updates = Tracks
            .Select(vm => new TrackTagUpdate(vm.Track.FilePath, vm.Track.Name, vm.Track.Index))
            .ToList();

        _messageBus.Publish(new SaveTrackTagsRequestedEvent(
            SelectedTrackCollection,
            SelectedTrackCollection.Name,
            SelectedTrackCollection.Artist,
            SelectedTrackCollection.Year,
            updates));
    }

    private void OnAlbumUpdated(AlbumUpdatedEvent e)
    {
        if (e.Album.CollectionId != SelectedTrackCollection?.CollectionId)
        {
            return;
        }

        _dispatcher.Post(() =>
        {
            SelectedTrackCollection = e.Album;
            SyncCollectionHeader();
            UpdateCurrentAlbumViewModel();
            Tracks.Clear();
            Tracks.AddRange(e.Album.OrderedTracks.Cast<Models.AlbumTrack>().Select(CreateTrackViewModel));
            RebuildItems();
        });
    }

    private void TrackChanged(TrackChangedEvent e)
    {
        SelectedTrackIndex = e.TrackIndex;
    }
}