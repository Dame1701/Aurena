// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Reactive;
using Audora.Core;
using Audora.Core.Abstractions;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.UI;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using ReactiveUI;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Data.Repository;

namespace RetroFormats.Plugin.Library;

internal sealed class RetroTrackListViewModel : ReactiveObject, IPluginDetailsViewModel
{
    private readonly IAudioPlayService _audioPlayService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private RetroCollection? _collection;
    private string _collectionArtist = string.Empty;
    private string _collectionName = string.Empty;
    private string _collectionYear = string.Empty;
    private bool _isEditMode;
    private List<RetroTrack>? _orderedTracks;

    public RetroTrackListViewModel(
        IMemoryMessageBus messageBus,
        IAudioPlayService audioPlayService,
        IServiceScopeFactory serviceScopeFactory)
    {
        _messageBus = messageBus;
        _audioPlayService = audioPlayService;
        _serviceScopeFactory = serviceScopeFactory;

        messageBus.Subscribe<MediaBrowserTrackCollectionChangedEvent>(OnTrackCollectionChanged)
            .BindToApplicationLifetime();
        messageBus.Subscribe<TrackChangedEvent>(e =>
                Dispatcher.UIThread.Post(() => SelectedItemIndex = TrackIndexToListIndex(e.TrackIndex)))
            .BindToApplicationLifetime();

        BackCommand = ReactiveCommand.Create(Back);
        EditCommand = ReactiveCommand.Create(EnterEditMode);
        ExitEditCommand = ReactiveCommand.Create(ExitEditMode);
        SaveCommand = ReactiveCommand.CreateFromTask(SaveAsync);
        ItemDoubleClickedCommand = ReactiveCommand.Create<int>(OnItemDoubleClicked);
    }

    public ObservableCollection<object> Items { get; } = [];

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

    public string CollectionYear
    {
        get => _collectionYear;
        private set => this.RaiseAndSetIfChanged(ref _collectionYear, value);
    }

    public int TrackCount => Items.OfType<RetroTrackItemViewModel>().Count();

    public bool IsEditMode
    {
        get => _isEditMode;
        private set
        {
            this.RaiseAndSetIfChanged(ref _isEditMode, value);
            this.RaisePropertyChanged(nameof(IsNotEditMode));
            foreach (var item in Items.OfType<RetroTrackItemViewModel>())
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

    private void Back()
    {
        _messageBus.Publish(new MediaBrowserViewChangedEvent(MediaBrowserViewType.MediaPanels));
    }

    private void EnterEditMode()
    {
        IsEditMode = true;
    }

    private void ExitEditMode()
    {
        foreach (var item in Items.OfType<RetroTrackItemViewModel>())
        {
            item.ResetEditFields();
        }

        EditCollectionName = _collection?.CustomName ?? _collection?.Name ?? string.Empty;
        EditCollectionArtist = _collection?.CustomArtist ?? string.Empty;
        EditCollectionYear = _collection?.CustomYear ?? string.Empty;
        IsEditMode = false;
    }

    private async Task SaveAsync()
    {
        if (_collection == null)
        {
            return;
        }

        foreach (var item in Items.OfType<RetroTrackItemViewModel>())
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

        SyncCollectionHeader();
        foreach (var item in Items.OfType<RetroTrackItemViewModel>())
        {
            item.RaiseDisplayNameChanged();
        }

        IsEditMode = false;
    }

    private void ApplyCollectionEdits()
    {
        if (_collection == null)
        {
            return;
        }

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

    private void OnItemDoubleClicked(int listIndex)
    {
        var trackIndex = ListIndexToTrackIndex(listIndex);
        if (trackIndex >= 0)
        {
            PlayAtIndex(trackIndex);
        }
    }

    private void PlayAtIndex(int trackIndex)
    {
        if (_collection == null || _orderedTracks == null)
        {
            return;
        }

        if (trackIndex < 0 || trackIndex >= _orderedTracks.Count)
        {
            return;
        }

        var trackCollection = new RetroTrackCollection
        {
            CollectionId = _collection.Id,
            Name = _collection.CustomName ?? _collection.Name,
            OrderedTracks = _orderedTracks.Cast<ITrack>().ToList(),
            SourceCollection = _collection
        };
        _messageBus.Publish(new MediaEngineTrackChangedEvent(trackCollection, trackIndex));
    }

    private int TrackIndexToListIndex(int trackIndex)
    {
        var count = 0;
        for (var i = 0; i < Items.Count; i++)
        {
            if (Items[i] is not RetroFileGroupHeaderViewModel)
            {
                if (count == trackIndex)
                {
                    return i;
                }

                count++;
            }
        }

        return -1;
    }

    private int ListIndexToTrackIndex(int listIndex)
    {
        if (listIndex < 0 || listIndex >= Items.Count)
        {
            return -1;
        }

        if (Items[listIndex] is RetroFileGroupHeaderViewModel)
        {
            return -1;
        }

        var count = 0;
        for (var i = 0; i < listIndex; i++)
        {
            if (Items[i] is not RetroFileGroupHeaderViewModel)
            {
                count++;
            }
        }

        return count;
    }

    private void OnTrackCollectionChanged(MediaBrowserTrackCollectionChangedEvent e)
    {
        if (e.TrackCollection is not RetroTrackCollection retroTrackCollection)
        {
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            if (retroTrackCollection.CollectionId == _collection?.Id)
            {
                this.RaisePropertyChanged(nameof(SelectedItemIndex));
                return;
            }

            IsEditMode = false;
            _collection = retroTrackCollection.SourceCollection;

            Items.Clear();
            _orderedTracks = null;

            if (_collection != null)
            {
                var groups = _collection.Tracks
                    .GroupBy(t => Path.GetFileNameWithoutExtension(t.FilePath))
                    .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                _orderedTracks = groups
                    .SelectMany(g => g.OrderBy(t => t.SubsongIndex))
                    .ToList();

                foreach (var group in groups)
                {
                    Items.Add(new RetroFileGroupHeaderViewModel(group.Key));
                    foreach (var track in group.OrderBy(t => t.SubsongIndex))
                    {
                        Items.Add(new RetroTrackItemViewModel(track));
                    }
                }
            }

            EditCollectionName = _collection?.CustomName ?? _collection?.Name ?? string.Empty;
            EditCollectionArtist = _collection?.CustomArtist ?? string.Empty;
            EditCollectionYear = _collection?.CustomYear ?? string.Empty;

            SyncCollectionHeader();
            SelectedItemIndex = _audioPlayService.PlayingTrackIndex;
        });
    }

    private void SyncCollectionHeader()
    {
        CollectionName = _collection?.CustomName ?? _collection?.Name ?? string.Empty;
        CollectionArtist = _collection?.CustomArtist ?? string.Empty;
        CollectionYear = _collection?.CustomYear ?? string.Empty;
        this.RaisePropertyChanged(nameof(TrackCount));
    }
}