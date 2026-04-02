// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Windows.Input;
using Audora.Core;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using DynamicData;
using ReactiveUI;

namespace Audora.UI.Common;

public class TrackListViewModel : ReactiveObject
{
    private readonly IAudioPlayService _audioPlayService;
    private readonly IMemoryMessageBus _messageBus;
    private string _editCollectionArtist = string.Empty;
    private string _editCollectionName = string.Empty;

    private string _editCollectionYear = string.Empty;
    private bool _isEditMode;
    private int _selectedTrackIndex;

    public TrackListViewModel(
        IMemoryMessageBus messageBus,
        IAudioPlayService audioPlayService)
    {
        _messageBus = messageBus;

        _messageBus.Subscribe<MediaBrowserTrackCollectionChangedEvent>(TrackCollectionChanged);
        _messageBus.Subscribe<TrackChangedEvent>(TrackChanged);

        _audioPlayService = audioPlayService;

        BackToMainViewCommand = ReactiveCommand.Create(BackToAlbums);
        ItemDoubleClickedCommand = ReactiveCommand.Create<int>(ItemDoubleClicked);
        EditCommand = ReactiveCommand.Create(EnterEditMode);
        CancelEditCommand = ReactiveCommand.Create(CancelEdit);
        SaveTagsCommand = ReactiveCommand.CreateFromTask(SaveTagsAsync);
    }

    public ICommand BackToMainViewCommand { get; }

    public ICommand ItemDoubleClickedCommand { get; }

    public ICommand EditCommand { get; }

    public ICommand CancelEditCommand { get; }

    public ICommand SaveTagsCommand { get; }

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
        }
    }

    public TrackCollection? SelectedTrackCollection { get; private set; }

    public ObservableCollection<TrackViewModel> Tracks { get; } = [];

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

    public string EditCollectionName
    {
        get => _editCollectionName;
        set => this.RaiseAndSetIfChanged(ref _editCollectionName, value);
    }

    public string EditCollectionArtist
    {
        get => _editCollectionArtist;
        set => this.RaiseAndSetIfChanged(ref _editCollectionArtist, value);
    }

    public string EditCollectionYear
    {
        get => _editCollectionYear;
        set => this.RaiseAndSetIfChanged(ref _editCollectionYear, value);
    }

    private TrackViewModel CreateTrackViewModel(Track track)
    {
        var vm = new TrackViewModel(track);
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
        RenumberAndUpdateMoveability();
    }

    private void MoveTrackDown(TrackViewModel vm)
    {
        var index = Tracks.IndexOf(vm);
        if (index < 0 || index >= Tracks.Count - 1)
        {
            return;
        }

        Tracks.Move(index, index + 1);
        RenumberAndUpdateMoveability();
    }

    private void RenumberAndUpdateMoveability()
    {
        for (var i = 0; i < Tracks.Count; i++)
        {
            var vm = Tracks[i];
            vm.EditIndex = (i + 1).ToString();
            vm.CanMoveUp = i > 0;
            vm.CanMoveDown = i < Tracks.Count - 1;
        }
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

        RenumberAndUpdateMoveability();
        IsEditMode = true;
    }

    private void CancelEdit()
    {
        foreach (var vm in Tracks)
        {
            vm.IsEditMode = false;
        }

        IsEditMode = false;
    }

    private async Task SaveTagsAsync()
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

        // Null-reassign forces compiled bindings to re-evaluate sub-property paths
        // (e.g. SelectedTrackCollection.Name) — raising PropertyChanged alone is insufficient
        // when the object reference hasn't changed.
        var savedCollection = SelectedTrackCollection;
        SelectedTrackCollection = null;
        this.RaisePropertyChanged(nameof(SelectedTrackCollection));
        SelectedTrackCollection = savedCollection;
        this.RaisePropertyChanged(nameof(SelectedTrackCollection));

        IsEditMode = false;

        await Task.CompletedTask;
    }

    private void TrackCollectionChanged(MediaBrowserTrackCollectionChangedEvent e)
    {
        if (e.TrackCollection is not null && e.TrackCollection.CollectionId == SelectedTrackCollection?.CollectionId)
        {
            if (e.TrackCollection.OrderedTracks.Count == Tracks.Count)
                return;

            SelectedTrackCollection = e.TrackCollection;
            Tracks.Clear();
            Tracks.AddRange(e.TrackCollection.OrderedTracks.Select(CreateTrackViewModel));
            AutoFixTrackNumbersIfNeeded();
            return;
        }

        // Exit edit mode when the collection changes.
        IsEditMode = false;

        SelectedTrackCollection = e.TrackCollection;
        Tracks.Clear();

        if (SelectedTrackCollection is not null)
        {
            Tracks.AddRange(SelectedTrackCollection.OrderedTracks.Select(CreateTrackViewModel));
            AutoFixTrackNumbersIfNeeded();
        }

        TrackChanged(new TrackChangedEvent(_audioPlayService.PlayingTrackIndex));

        this.RaisePropertyChanged(nameof(SelectedTrackCollection));
        this.RaisePropertyChanged(nameof(CanEdit));
        this.RaisePropertyChanged(nameof(ShowEditButton));
    }

    private void AutoFixTrackNumbersIfNeeded()
    {
        if (SelectedTrackCollection is null || !SelectedTrackCollection.IsEditable)
        {
            return;
        }

        var hasBrokenNumbers = Tracks.Any(vm => vm.Track.Index <= 0)
                               || Tracks.GroupBy(vm => vm.Track.Index).Any(g => g.Count() > 1);

        if (!hasBrokenNumbers)
        {
            return;
        }

        // Renumber sequentially in display order and persist to files and DB.
        for (var i = 0; i < Tracks.Count; i++)
        {
            Tracks[i].Track.Index = i + 1;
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

    private void TrackChanged(TrackChangedEvent e)
    {
        SelectedTrackIndex = e.TrackIndex;
    }
}