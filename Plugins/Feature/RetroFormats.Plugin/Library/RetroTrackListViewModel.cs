// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Reactive;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.Extensions;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Extensibility;
using Aurena.Infrastructure.Data;
using Aurena.UI;
using Aurena.UI.Common;
using Aurena.UI.TrackList;
using Aurena.Workflow.Abstractions;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Data.Repository;
using RetroFormats.Plugin.Events;
using RetroFormats.Plugin.Settings;

namespace RetroFormats.Plugin.Library;

internal sealed class RetroTrackListViewModel : TrackDetailsViewModelBase
{
    private readonly IReadOnlyList<ICollectionContextAction> _collectionActions;
    private readonly RetroCollectionLoader _collectionLoader;
    private readonly TrackContextActions _contextActions;
    private readonly IFavouriteService _favouriteService;
    private readonly ILogger<RetroTrackListViewModel> _logger;
    private readonly ILoudnessService _loudnessService;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IRatingService _ratingService;
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly RetroFormatsSettings _settings;
    private readonly CompositeDisposable _trackSubscriptions = new();

    // The badge-filtered view of _collection: the same subsongs, narrowed to the grid's active facet selection.
    // Rows and the collection handed to playback are both built from this, so their indices stay consistent,
    // while _collection stays the authoritative full object edits and save act on. Equal to _collection when no
    // filter is active.
    private readonly IWorkflowEngine _workflowEngine;
    private RetroCollection? _collection;
    private bool _isEditMode;
    private List<RetroTrack>? _orderedTracks;

    // The grid's current facet selection, kept in sync via RetroCollectionFilterChangedEvent so a collection
    // opened (or re-filtered live) shows only the matching subsongs. Empty until the grid narrows.
    private BadgeFilter _trackFilter = BadgeFilter.Empty;

    private RetroCollection? _visibleCollection;

    public RetroTrackListViewModel(
        IMemoryMessageBus messageBus,
        IAudioPlayService audioPlayService,
        RetroCollectionLoader collectionLoader,
        IRatingService ratingService,
        IFavouriteService favouriteService,
        ILoudnessService loudnessService,
        IMediaPoolService mediaPoolService,
        IServiceScopeFactory serviceScopeFactory,
        IEnumerable<ICollectionContextAction> collectionActions,
        TrackContextActions contextActions,
        RetroFormatsSettings settings,
        IWorkflowEngine workflowEngine,
        ILogger<RetroTrackListViewModel> logger,
        IDispatcher dispatcher)
        : base(messageBus, audioPlayService, dispatcher)
    {
        _workflowEngine = workflowEngine;
        LoudnessStatus = new ScopedLoudnessStatusViewModel(messageBus, dispatcher);
        _collectionLoader = collectionLoader;
        _settings = settings;
        _collectionActions = collectionActions.ToList();
        _contextActions = contextActions;
        _ratingService = ratingService;
        _favouriteService = favouriteService;
        _loudnessService = loudnessService;
        _mediaPoolService = mediaPoolService;
        _serviceScopeFactory = serviceScopeFactory;
        _logger = logger;

        messageBus.Subscribe<MediaBrowserTrackCollectionChangedEvent>(OnTrackCollectionChanged);

        // If the collection currently shown is being deleted, leave the detail view before its rows vanish —
        // mirrors TrackListViewModel.OnDeleteAlbumRequested. Acting on the request (not the removed event) means
        // the view is already gone by the time the DB delete lands.
        messageBus.Subscribe<DeleteCollectionRequestEvent>(OnDeleteCollectionRequested);

        // The min-subsong-duration filter changed: refilter the open collection in place so subsongs
        // appear/disappear live, matching the grid's tile counts (which refresh off the same event).
        // SubscribeAsync (not a fire-and-forget Subscribe) so the bus serialises reloads — two rapid
        // settings changes can't run concurrent LoadAsync calls. The reload re-validates and mutates
        // on the UI thread, so the dispatcher, not the bus queue, is what guards this VM's state.
        messageBus.SubscribeAsync<RetroSettingsChangedEvent>(_ => ReloadOpenCollectionForFilterAsync());

        // The grid's badge filter changed: cache it and re-narrow the open collection's subsongs in place, so
        // the detail list tracks the visible tiles. In-memory re-narrow of the already-loaded set — no reload.
        messageBus.Subscribe<RetroCollectionFilterChangedEvent>(OnCollectionFilterChanged);

        // Track-change / player-state glow is handled by the base.
        messageBus.Subscribe<TrackRatingChangedEvent>(OnTrackRatingChanged);
        messageBus.Subscribe<TrackFavouriteChangedEvent>(OnTrackFavouriteChanged);
        messageBus.Subscribe<TrackLoudnessChangedEvent>(OnTrackLoudnessChanged);
        messageBus.Subscribe<TrackLoudnessMeasuredEvent>(OnTrackLoudnessMeasured);
        messageBus.Subscribe<ScopedLoudnessAnalysisCompletedEvent>(OnLoudnessAnalysisCompleted);

        BackCommand = ReactiveCommand.Create(NavigateBackToMediaPanels);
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

    /// <summary>The footer's caption. Yields the centre to the readout below while an analysis runs.</summary>
    public string TrackCountLabel => TrackCount == 1 ? "1 track" : $"{TrackCount} tracks";

    /// <summary>
    ///     The open collection's loudness-analysis readout — live while a run for <i>this</i> collection is in
    ///     flight, idle otherwise. Shared with the album track list (see
    ///     <see cref="ScopedLoudnessStatusViewModel" />), which follows its own collection the same way.
    /// </summary>
    public ScopedLoudnessStatusViewModel LoudnessStatus { get; }

    /// <summary>
    ///     The open collection as a grid-style view-model, purely so the header's context-menu button has the
    ///     same <c>ContextActions</c> the grid tile does — one contributed "Export…" entry, or none. Null until a
    ///     collection is shown. Rebuilt on each open rather than tracked live: the menu shows no collection
    ///     detail, and its action re-hydrates the collection fresh when run.
    /// </summary>
    public RetroCollectionViewModel? CurrentCollectionViewModel
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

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

    protected override IReadOnlyList<object> PlayingRowItems => Items;

    protected override Guid? OpenCollectionId => _collection is { } c ? (Guid)c.Id : null;

    public ReactiveCommand<Unit, Unit> BackCommand { get; }
    public ReactiveCommand<Unit, Unit> EditCommand { get; }
    public ReactiveCommand<Unit, Unit> ExitEditCommand { get; }
    public ReactiveCommand<Unit, Unit> SaveCommand { get; }
    public ReactiveCommand<int, Unit> ItemDoubleClickedCommand { get; }

    protected override void ClearSelection() => SelectedItemIndex = -1;

    // Navigation load: the host calls this directly (on the UI thread) so the collection is loaded
    // before the Tracks view is shown. Live re-sync of the already-open collection stays on the
    // broadcast handler below.
    public override void ShowCollection(TrackCollection collection, TrackId? focusTrackId)
    {
        if (collection is not RetroTrackCollection retroTrackCollection)
        {
            return;
        }

        // Re-opening the collection already shown (e.g. transport "back to playing"): the items are
        // unchanged, so don't reload — just re-resolve the selection/scroll (focus a searched row, else
        // bring the playing row into view).
        if (_collection is { } current && retroTrackCollection.CollectionId == (Guid)current.Id)
        {
            ReassertSelection(focusTrackId);
            return;
        }

        IsEditMode = false;
        PopulateFrom(retroTrackCollection.SourceCollection);
        ReassertSelection(focusTrackId);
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
        if (_visibleCollection == null || _orderedTracks == null)
        {
            return;
        }

        if (trackIndex < 0 || trackIndex >= _orderedTracks.Count)
        {
            return;
        }

        // trackIndex is the row's position in _orderedTracks, which is the same canonical order the visible
        // (badge-filtered) collection's OrderedTracks exposes, so it indexes the published snapshot correctly.
        MessageBus.PublishTrackChange(BuildTrackCollection(_visibleCollection), trackIndex);
    }

    // The playable collection wrapping the open source collection, exposing subsongs in the canonical
    // OrderedTracks order the rows are built against. Shared by playback (PlayAtIndex) and the row context
    // actions, so an enqueued subsong carries the exact collection + index playback would use.
    private static RetroTrackCollection BuildTrackCollection(RetroCollection collection)
        => new()
        {
            CollectionId = (Guid)collection.Id,
            Name = RetroCollectionNaming.DisplayName(collection.CustomName, collection.Name),
            SourceCollection = collection
        };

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
        // Rows and playback are built from the badge-filtered view so a filtered tile opens showing only the
        // matching subsongs; _collection stays the full object edits and save act on. Equal to source when no
        // filter is active. CurrentCollectionViewModel is built from the full collection — the header menu acts
        // on the collection's identity, not the filtered slice.
        _visibleCollection = source is null ? null : RetroCollectionFilter.Apply(source, _trackFilter);
        CurrentCollectionViewModel = source is null ? null : CollectionViewModelFor(source);

        // Follow this collection's loudness runs — including one already in flight, started from its grid tile
        // before it was opened. The scope key is the same collection id the menu submits.
        if (source is null)
        {
            LoudnessStatus.Unwatch();
        }
        else
        {
            LoudnessStatus.Watch(RetroTrack.Source, source.Id.ToString());
        }

        _trackSubscriptions.Clear();
        Items.Clear();
        _orderedTracks = null;

        if (_visibleCollection != null)
        {
            // Same canonical order the collection's OrderedTracks exposes, so the displayed rows (and
            // their indices) match playback and the Remote Web. Group the already-ordered list by file
            // to insert the headers — subsongs of a file are contiguous, so groups stay in order.
            _orderedTracks = RetroTrackOrdering.Ordered(_visibleCollection.Tracks);

            // The playable collection the rows index into — the same one PlayAtIndex publishes — so an
            // enqueued subsong carries the exact collection + ordered index playback would use.
            var trackCollection = BuildTrackCollection(_visibleCollection);

            // The running index tracks each subsong's position in _orderedTracks. Subsongs of a file are
            // contiguous, so the grouped emission order equals _orderedTracks order — the same position the
            // play path (ListIndexToTrackIndex) counts to.
            var trackIndex = 0;
            foreach (var group in _orderedTracks.GroupBy(t => Path.GetFileNameWithoutExtension(t.FilePath)))
            {
                Items.Add(new RetroFileGroupHeaderViewModel(group.First().DisplayFileName));
                foreach (var track in group)
                {
                    Items.Add(CreateTrackItemViewModel(track, trackCollection, trackIndex));
                    trackIndex++;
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

            OnUi(() =>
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

    // The grid's badge filter changed. Cache the new selection and re-narrow the open collection in place —
    // rebuilding the rows from the same already-loaded set (no reload), provided a collection is open and the
    // user isn't mid-edit (which would clobber unsaved field edits, and whose Save acts on the full collection).
    private void OnCollectionFilterChanged(RetroCollectionFilterChangedEvent e)
    {
        OnUi(() =>
        {
            _trackFilter = e.ToFilter();
            if (_isEditMode || _collection is not { } open)
            {
                return;
            }

            PopulateFrom(open);
            ReassertSelection(null);
        });
    }

    // Resolves what the list shows after a (re-)open: a search "go to subsong" selects the requested row
    // and scrolls to it; otherwise the selection is cleared and the playing row — marked by the breathing
    // glow, matched by identity — is brought into view. The selection never stands in for the playing
    // track, so a positional map across the re-grouped/filtered rows can't highlight the wrong one.
    private void ReassertSelection(TrackId? focusTrackId)
    {
        if (focusTrackId is { } focusId && _orderedTracks is not null
                                        && _orderedTracks.FindIndex(t => t.Id == focusId) is var trackIndex && trackIndex >= 0)
        {
            var listIndex = TrackIndexToListIndex(trackIndex);
            SelectedItemIndex = listIndex;
            PlayingRow.RefreshGlow(Items, OpenCollectionId);
            PlayingRow.ScrollTo(listIndex);
            return;
        }

        SelectedItemIndex = -1;
        PlayingRow.ScrollToPlaying(Items, OpenCollectionId);
    }

    private void OnDeleteCollectionRequested(DeleteCollectionRequestEvent e)
    {
        OnUi(() =>
        {
            if (_collection is { } current && e.Id == current.Id)
            {
                NavigateBackToMediaPanels();
            }
        });
    }

    // Live re-sync when the already-open collection is re-broadcast (e.g. the playing track moved).
    // Navigation to a different collection comes through ShowCollection.
    private void OnTrackCollectionChanged(MediaBrowserTrackCollectionChangedEvent e)
    {
        if (e.TrackCollection is not { } collection)
        {
            return;
        }

        OnUi(() =>
        {
            if (_collection is { } current && collection.CollectionId == (Guid)current.Id)
            {
                PlayingRow.RefreshGlow(Items, OpenCollectionId);
            }
        });
    }

    // Wraps the open collection in the same view-model the grid tile uses, so the header context menu is built
    // from exactly the same contributed actions. The summary carries only what a tile shows; the menu's action
    // re-hydrates the full collection through the loader when run.
    private RetroCollectionViewModel CollectionViewModelFor(RetroCollection collection)
    {
        var platforms = collection.Tracks
            .Select(t => t.Platform)
            .Distinct()
            .OrderBy(p => (int)p)
            .ToImmutableArray();
        var formats = collection.Tracks
            .Select(t => RetroFormatLabel.For(t.IsBeeper, t.FilePath))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToImmutableArray();
        var summary = new RetroCollectionSummary(
            collection.Id, collection.Name, collection.CustomName, collection.CustomArtist,
            collection.CustomYear, collection.DirectoryPath, collection.MediaPoolId, collection.Tracks.Count,
            platforms, formats);

        // This is the track list's own header menu, so it acts on whatever rows are selected below it.
        return new RetroCollectionViewModel(
            summary, _collectionActions, _collectionLoader.LoadAsync, _mediaPoolService, MessageBus,
            _workflowEngine, () => SelectedTrackIds, _settings.UseMachineArtwork);
    }

    private RetroTrackItemViewModel CreateTrackItemViewModel(RetroTrack track, TrackCollection collection, int index)
    {
        var vm = new RetroTrackItemViewModel(track, _contextActions.Build(track, collection, index))
        {
            Rating = _ratingService.GetRating(track.SourceId, track.Id),
            Loudness = _loudnessService.GetLoudness(track.SourceId, track.Id)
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

        vm.IsFavourite = _favouriteService.IsFavourite(track.SourceId, track.Id);
        var persistFavourite = ReactiveCommand.CreateFromTask<bool>(
            favourite => _favouriteService.SetFavouriteAsync(track.SourceId, track.Id, favourite));
        persistFavourite.ThrownExceptions.Subscribe(ex =>
            _logger.LogUiOperationFailed("persist track favourite", ex));

        _trackSubscriptions.Add(persistFavourite);
        _trackSubscriptions.Add(vm.WhenAnyValue(x => x.IsFavourite)
            .Skip(1)
            .DistinctUntilChanged()
            .InvokeCommand(persistFavourite));

        return vm;
    }

    private void OnTrackRatingChanged(TrackRatingChangedEvent e)
    {
        if (e.SourceId != RetroTrack.Source)
        {
            return;
        }

        OnUi(() =>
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

    // A favourite changed elsewhere (another view, or a Subsonic client). Reflect it on the matching subsong
    // row so the heart fills/empties live. The WhenAnyValue write-back is a no-op — DistinctUntilChanged
    // swallows the already-equal value, so this never echoes back to the service. Filtered to the retro source.
    private void OnTrackFavouriteChanged(TrackFavouriteChangedEvent e)
    {
        if (e.SourceId != RetroTrack.Source)
        {
            return;
        }

        OnUi(() =>
        {
            foreach (var item in Items.OfType<RetroTrackItemViewModel>())
            {
                if (item.Track.Id == e.TrackId)
                {
                    item.IsFavourite = e.IsFavourite;
                }
            }
        });
    }

    // A background scan measured a track's loudness. Reflect it on the matching subsong row (and its
    // track) in place so the badge lights without a reload. Filtered to the retro source.
    private void OnTrackLoudnessChanged(TrackLoudnessChangedEvent e)
    {
        if (e.SourceId != RetroTrack.Source)
        {
            return;
        }

        OnUi(() =>
        {
            foreach (var item in Items.OfType<RetroTrackItemViewModel>())
            {
                if (item.Track.Id == e.TrackId)
                {
                    item.Loudness = e.Loudness;
                    item.Track.Loudness = e.Loudness;
                }
            }
        });
    }

    // A running analysis has just measured this subsong. Light its badge now rather than at the module's
    // commit — a module is committed as a unit, so a long multi-subsong tune would otherwise stay dark
    // until all of it finished. The stored value follows in OnTrackLoudnessChanged.
    private void OnTrackLoudnessMeasured(TrackLoudnessMeasuredEvent e)
    {
        if (e.SourceId != RetroTrack.Source)
        {
            return;
        }

        OnUi(() =>
        {
            foreach (var item in Items.OfType<RetroTrackItemViewModel>())
            {
                if (item.Track.Id == e.TrackId)
                {
                    item.LoudnessMeasured = true;
                }
            }
        });
    }

    // Flash the header artwork when a loudness analysis of the collection shown here finishes — the same
    // acknowledgement the album header gives. Filtered to the open collection; the grid tile (a separate VM
    // instance) flashes via RetroLibraryPluginViewModel's own subscription.
    private void OnLoudnessAnalysisCompleted(ScopedLoudnessAnalysisCompletedEvent e)
    {
        if (e.SourceId != RetroTrack.Source || !RetroCollectionId.TryParse(e.ScopeKey, out var collectionId))
        {
            return;
        }

        OnUi(() =>
        {
            if (CurrentCollectionViewModel is { } vm && vm.Id == collectionId)
            {
                vm.FlashArtwork();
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
        this.RaisePropertyChanged(nameof(TrackCountLabel));
    }
}