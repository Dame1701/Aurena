// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Reactive;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Events;
using Aurena.Core.Extensions;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Aurena.UI;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Data.Repository;
using RetroFormats.Plugin.Events;

namespace RetroFormats.Plugin.Library;

internal sealed class RetroTrackListViewModel : ReactiveObject, IPluginDetailsViewModel
{
    private readonly IAudioPlayService _audioPlayService;
    private readonly RetroCollectionLoader _collectionLoader;
    private readonly IDispatcher _dispatcher;
    private readonly ILogger<RetroTrackListViewModel> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IRatingService _ratingService;
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly CompositeDisposable _trackSubscriptions = new();
    private readonly Subject<int> _scrollToListIndex = new();
    private RetroCollection? _collection;
    private bool _isEditMode;
    private List<RetroTrack>? _orderedTracks;

    public RetroTrackListViewModel(
        IMemoryMessageBus messageBus,
        IAudioPlayService audioPlayService,
        RetroCollectionLoader collectionLoader,
        IRatingService ratingService,
        IServiceScopeFactory serviceScopeFactory,
        ILogger<RetroTrackListViewModel> logger,
        IDispatcher dispatcher)
    {
        _messageBus = messageBus;
        _audioPlayService = audioPlayService;
        _collectionLoader = collectionLoader;
        _ratingService = ratingService;
        _serviceScopeFactory = serviceScopeFactory;
        _logger = logger;
        _dispatcher = dispatcher;

        messageBus.Subscribe<MediaBrowserTrackCollectionChangedEvent>(OnTrackCollectionChanged);

        // The min-subsong-duration filter changed: refilter the open collection in place so subsongs
        // appear/disappear live, matching the grid's tile counts (which refresh off the same event).
        // SubscribeAsync (not a fire-and-forget Subscribe) so the bus serialises reloads — two rapid
        // settings changes can't run concurrent LoadAsync calls. The reload re-validates and mutates
        // on the UI thread, so the dispatcher, not the bus queue, is what guards this VM's state.
        messageBus.SubscribeAsync<RetroSettingsChangedEvent>(_ => ReloadOpenCollectionForFilterAsync());

        messageBus.Subscribe<TrackChangedEvent>(_ => _dispatcher.Post(OnPlayingTrackChanged));

        messageBus.Subscribe<MediaPlayerStateChangedEvent>(_ => _dispatcher.Post(UpdatePlayingHighlight));

        messageBus.Subscribe<TrackRatingChangedEvent>(OnTrackRatingChanged);

        BackCommand = ReactiveCommand.Create(Back);
        EditCommand = ReactiveCommand.Create(EnterEditMode);
        ExitEditCommand = ReactiveCommand.Create(ExitEditMode);
        SaveCommand = ReactiveCommand.CreateFromTask(SaveAsync);
        ItemDoubleClickedCommand = ReactiveCommand.Create<int>(OnItemDoubleClicked);
    }

    public ObservableCollection<object> Items { get; } = [];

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

    public string CollectionYear
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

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

    // Emits the Items-list index the view should scroll into view when playback advances to a new row.
    // A track change clears the selection, so the selection binding can't carry the scroll — this does.
    public IObservable<int> ScrollToListIndex => _scrollToListIndex;

    public ReactiveCommand<Unit, Unit> BackCommand { get; }
    public ReactiveCommand<Unit, Unit> EditCommand { get; }
    public ReactiveCommand<Unit, Unit> ExitEditCommand { get; }
    public ReactiveCommand<Unit, Unit> SaveCommand { get; }
    public ReactiveCommand<int, Unit> ItemDoubleClickedCommand { get; }

    // Navigation load: the host calls this directly (on the UI thread) so the collection is loaded
    // before the Tracks view is shown. Live re-sync of the already-open collection stays on the
    // broadcast handler below.
    public void ShowCollection(TrackCollection collection, TrackId? focusTrackId)
    {
        if (collection is not RetroTrackCollection retroTrackCollection)
        {
            return;
        }

        // Re-opening the collection already shown (e.g. transport "back to playing"): the items are
        // unchanged and SelectedItemIndex is already kept current by TrackChanged, so don't reload —
        // just re-assert the selection so the ListBox reflects the playing track.
        if (_collection is { } current && retroTrackCollection.CollectionId == (Guid)current.Id)
        {
            // Already open: a search "go to subsong" still focuses the requested row. Otherwise re-sync
            // the ListBox to a surviving manual selection, or — if a track change has since cleared it —
            // just bring the playing row back into view.
            if (focusTrackId is not null)
            {
                ReassertSelection(focusTrackId);
            }
            else if (SelectedItemIndex >= 0)
            {
                this.RaisePropertyChanged(nameof(SelectedItemIndex));
            }
            else
            {
                ScrollPlayingTrackIntoView();
            }

            return;
        }

        IsEditMode = false;
        PopulateFrom(retroTrackCollection.SourceCollection);
        ReassertSelection(focusTrackId);
    }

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

        EditCollectionName = _collection is null
            ? string.Empty
            : RetroCollectionNaming.DisplayName(_collection.CustomName, _collection.Name);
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
        var repo = scope.ServiceProvider.GetRequiredService<RetroRepository>();

        var col = await repo.FindCollectionAsync(_collection.Id);
        if (col != null)
        {
            col.CustomName = _collection.CustomName;
            col.CustomArtist = _collection.CustomArtist;
            col.CustomYear = _collection.CustomYear;
        }

        foreach (var track in _collection.Tracks)
        {
            var dbTrack = await repo.FindTrackByIdAsync(track.Id);
            dbTrack?.CustomName = track.CustomName;
        }

        await scope.ServiceProvider.GetRequiredService<IUnitOfWork<RetroContext>>().SaveChangesAsync();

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

        // The edit field is pre-filled with the cleaned display name, so compare against that same
        // cleaned auto-name: an unchanged name clears CustomName (keeps showing the derived name)
        // rather than persisting the spaced form as a redundant custom override.
        var trimmedName = EditCollectionName.Trim();
        _collection.CustomName =
            string.IsNullOrEmpty(trimmedName) || trimmedName == RetroCollectionNaming.CleanAutoName(_collection.Name)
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
            CollectionId = (Guid)_collection.Id,
            Name = RetroCollectionNaming.DisplayName(_collection.CustomName, _collection.Name),
            OrderedTracks = _orderedTracks.Cast<ITrack>().ToList(),
            SourceCollection = _collection
        };
        _messageBus.PublishTrackChange(trackCollection, trackIndex);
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

    // Rebuilds the subsong rows (and edit/header fields) from a freshly-loaded collection. Shared by
    // the navigation load and the live filter-change reload, so both produce identical grouping/order.
    private void PopulateFrom(RetroCollection? source)
    {
        _collection = source;

        _trackSubscriptions.Clear();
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
                Items.Add(new RetroFileGroupHeaderViewModel(group.First().DisplayFileName));
                foreach (var track in group.OrderBy(t => t.SubsongIndex))
                {
                    Items.Add(CreateTrackItemViewModel(track));
                }
            }
        }

        EditCollectionName = _collection is null
            ? string.Empty
            : RetroCollectionNaming.DisplayName(_collection.CustomName, _collection.Name);
        EditCollectionArtist = _collection?.CustomArtist ?? string.Empty;
        EditCollectionYear = _collection?.CustomYear ?? string.Empty;

        SyncCollectionHeader();
    }

    // Re-hydrates the open collection through the loader (which applies the current min-duration
    // filter), then rebuilds the rows on the UI thread — provided the same collection is still open and
    // the user isn't mid-edit (which would clobber unsaved field edits).
    private async Task ReloadOpenCollectionForFilterAsync()
    {
        if (_isEditMode || _collection is not { } open)
        {
            return;
        }

        var id = open.Id;
        try
        {
            var reloaded = await _collectionLoader.LoadAsync(id);
            if (reloaded?.SourceCollection is not { } source)
            {
                return;
            }

            _dispatcher.Post(() =>
            {
                // The user may have navigated away or entered edit mode while we loaded.
                if (_isEditMode || _collection is not { } current || current.Id != id)
                {
                    return;
                }

                PopulateFrom(source);
                ReassertSelection(null);
            });
        }
        catch (Exception ex)
        {
            _logger.LogUiOperationFailed("refilter open retro collection", ex);
        }
    }

    // Selects the focused subsong (search "go to subsong") or, by default, the playing track.
    private void ReassertSelection(TrackId? focusTrackId)
    {
        if (focusTrackId is { } focusId && _orderedTracks is not null)
        {
            var trackIndex = _orderedTracks.FindIndex(t => t.Id == focusId);
            if (trackIndex >= 0)
            {
                SelectedItemIndex = TrackIndexToListIndex(trackIndex);
                return;
            }
        }

        // No focus target: select the playing subsong only when this collection is the one playing.
        // Matched by track identity (not by the audio service's positional index) — the displayed rows
        // are grouped/ordered differently from the playing snapshot, and a live filter change can shift
        // every index, so a positional map would highlight the wrong row. Opening any other collection,
        // or a playing track that isn't in the (filtered) list, clears the selection.
        SelectedItemIndex = PlayingTrackIdInOpenCollection() is { } playingId && _orderedTracks is not null
            ? TrackIndexToListIndex(_orderedTracks.FindIndex(t => t.Id == playingId))
            : -1;
        UpdatePlayingHighlight();
    }

    // The currently-playing subsong's id when this open collection is the one playing; null otherwise.
    private TrackId? PlayingTrackIdInOpenCollection()
        => _collection is { } open
           && _audioPlayService.PlayingTrackCollection is { } playing
           && playing.CollectionId == (Guid)open.Id
            ? _audioPlayService.GetTrackFromIndex(_audioPlayService.PlayingTrackIndex)?.Id
            : null;

    // A transport track change (next/previous, or auto-advance). The playing row is shown by the
    // breathing glow alone, so a manual selection must not follow playback: clear it (the highlighted
    // row simply disappears) and scroll the new playing row into view instead — but only while this
    // open collection is the one playing, so a skip in some other collection leaves our selection be.
    private void OnPlayingTrackChanged()
    {
        UpdatePlayingHighlight();

        // Only react when our open collection is the one playing — a skip elsewhere leaves us alone.
        if (PlayingTrackIdInOpenCollection() is null)
        {
            return;
        }

        SelectedItemIndex = -1;
        ScrollPlayingTrackIntoView();
    }

    // Scrolls the breathing (currently-playing) row into view, but only while this open collection is
    // the one playing. Used both as playback advances and when the collection is re-opened (e.g. the
    // transport's "back to playing"), where the cleared selection can no longer carry the scroll.
    private void ScrollPlayingTrackIntoView()
    {
        if (PlayingTrackIdInOpenCollection() is { } playingId && _orderedTracks is not null)
        {
            var listIndex = TrackIndexToListIndex(_orderedTracks.FindIndex(t => t.Id == playingId));
            if (listIndex >= 0)
            {
                _scrollToListIndex.OnNext(listIndex);
            }
        }
    }

    // Marks the single playing row as breathing — but only while playback is active and the open
    // collection is the one being played. Any other state clears every row, so the animation stops
    // on pause and never runs on a collection that isn't playing.
    private void UpdatePlayingHighlight()
    {
        var playingId = _audioPlayService.State == PlayerState.Playing
            ? PlayingTrackIdInOpenCollection()
            : null;

        foreach (var item in Items.OfType<RetroTrackItemViewModel>())
        {
            item.IsBreathing = playingId is { } id && item.Track.Id == id;
        }
    }

    // Live re-sync when the already-open collection is re-broadcast (e.g. the playing track moved).
    // Navigation to a different collection comes through ShowCollection.
    private void OnTrackCollectionChanged(MediaBrowserTrackCollectionChangedEvent e)
    {
        if (e.TrackCollection is not RetroTrackCollection retroTrackCollection)
        {
            return;
        }

        _dispatcher.Post(() =>
        {
            if (_collection is { } current && retroTrackCollection.CollectionId == (Guid)current.Id)
            {
                this.RaisePropertyChanged(nameof(SelectedItemIndex));
                UpdatePlayingHighlight();
            }
        });
    }

    private RetroTrackItemViewModel CreateTrackItemViewModel(RetroTrack track)
    {
        var vm = new RetroTrackItemViewModel(track)
        {
            Rating = _ratingService.GetRating(track.SourceId, track.Id)
        };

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
        if (e.SourceId != "retro")
        {
            return;
        }

        _dispatcher.Post(() =>
        {
            foreach (var item in Items.OfType<RetroTrackItemViewModel>())
            {
                if (item.Track.Id == e.TrackId)
                {
                    item.Rating = e.Rating;
                    item.Track.Rating = e.Rating;
                }
            }
        });
    }

    private void SyncCollectionHeader()
    {
        CollectionName = _collection is null
            ? string.Empty
            : RetroCollectionNaming.DisplayName(_collection.CustomName, _collection.Name);
        CollectionArtist = _collection?.CustomArtist ?? string.Empty;
        CollectionYear = _collection?.CustomYear ?? string.Empty;
        this.RaisePropertyChanged(nameof(TrackCount));
    }
}