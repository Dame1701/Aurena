// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Reactive;
using Microsoft.Extensions.DependencyInjection;
using ReactiveUI;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Data.Repository;

namespace RetroFormats.Plugin.Library;

internal sealed class RetroTrackListViewModel : ReactiveObject
{
    private readonly RetroCollection _collection;
    private readonly Action<int> _playAtIndex;
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private bool _isEditMode;

    public RetroTrackListViewModel(
        RetroCollection collection,
        IServiceScopeFactory serviceScopeFactory,
        Action<int> playAtIndex,
        Action back)
    {
        _collection = collection;
        _serviceScopeFactory = serviceScopeFactory;
        _playAtIndex = playAtIndex;

        EditCollectionName = collection.CustomName ?? collection.Name;
        EditCollectionArtist = collection.CustomArtist ?? string.Empty;
        EditCollectionYear = collection.CustomYear ?? string.Empty;

        Items = new ObservableCollection<RetroTrackItemViewModel>(
            collection.Tracks.Select(t => new RetroTrackItemViewModel(t)));

        BackCommand = ReactiveCommand.Create(back);
        EditCommand = ReactiveCommand.Create(EnterEditMode);
        ExitEditCommand = ReactiveCommand.Create(ExitEditMode);
        SaveCommand = ReactiveCommand.CreateFromTask(SaveAsync);
        ItemDoubleClickedCommand = ReactiveCommand.Create<int>(OnItemDoubleClicked);
    }

    public Guid CollectionId => _collection.Id;
    public ObservableCollection<RetroTrackItemViewModel> Items { get; }

    public string CollectionName => _collection.CustomName ?? _collection.Name;
    public string CollectionArtist => _collection.CustomArtist ?? string.Empty;
    public string CollectionYear => _collection.CustomYear ?? string.Empty;
    public int TrackCount => _collection.Tracks.Count;

    public bool IsEditMode
    {
        get => _isEditMode;
        private set
        {
            this.RaiseAndSetIfChanged(ref _isEditMode, value);
            this.RaisePropertyChanged(nameof(IsNotEditMode));
            foreach (var item in Items)
            {
                item.IsEditMode = value;
            }
        }
    }

    public bool IsNotEditMode => !_isEditMode;

    public string EditCollectionName
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string EditCollectionArtist
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string EditCollectionYear
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public int SelectedItemIndex
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = -1;

    public ReactiveCommand<Unit, Unit> BackCommand { get; }
    public ReactiveCommand<Unit, Unit> EditCommand { get; }
    public ReactiveCommand<Unit, Unit> ExitEditCommand { get; }
    public ReactiveCommand<Unit, Unit> SaveCommand { get; }
    public ReactiveCommand<int, Unit> ItemDoubleClickedCommand { get; }

    private void EnterEditMode()
    {
        IsEditMode = true;
    }

    private void ExitEditMode()
    {
        foreach (var item in Items)
        {
            item.ResetEditFields();
        }

        EditCollectionName = _collection.CustomName ?? _collection.Name;
        EditCollectionArtist = _collection.CustomArtist ?? string.Empty;
        EditCollectionYear = _collection.CustomYear ?? string.Empty;
        IsEditMode = false;
    }

    private async Task SaveAsync()
    {
        foreach (var item in Items)
        {
            item.ApplyEdits();
        }

        ApplyCollectionEdits();

        using var scope = _serviceScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<RetroContext>();

        var col = await context.Collections.FindAsync(_collection.Id);
        if (col != null)
        {
            col.CustomName = _collection.CustomName;
            col.CustomArtist = _collection.CustomArtist;
            col.CustomYear = _collection.CustomYear;
        }

        foreach (var track in _collection.Tracks)
        {
            var dbTrack = await context.Tracks.FindAsync(track.Id);
            if (dbTrack != null)
            {
                dbTrack.CustomName = track.CustomName;
            }
        }

        await context.SaveChangesAsync();

        this.RaisePropertyChanged(nameof(CollectionName));
        this.RaisePropertyChanged(nameof(CollectionArtist));
        this.RaisePropertyChanged(nameof(CollectionYear));
        foreach (var item in Items)
        {
            item.RaiseDisplayNameChanged();
        }

        IsEditMode = false;
    }

    private void ApplyCollectionEdits()
    {
        var trimmedName = EditCollectionName.Trim();
        _collection.CustomName = string.IsNullOrEmpty(trimmedName) || trimmedName == _collection.Name
            ? null
            : trimmedName;
        _collection.CustomArtist = string.IsNullOrWhiteSpace(EditCollectionArtist)
            ? null
            : EditCollectionArtist.Trim();
        _collection.CustomYear = string.IsNullOrWhiteSpace(EditCollectionYear)
            ? null
            : EditCollectionYear.Trim();
    }

    private void OnItemDoubleClicked(int index)
    {
        if (index >= 0)
        {
            _playAtIndex(index);
        }
    }
}