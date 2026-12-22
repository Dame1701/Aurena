// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections;
using System.Reactive;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using Albums.Plugin.Data;
using Albums.Plugin.Events;
using Albums.Plugin.Tracks;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.Extensions;
using Aurena.Core.MediaLibrary;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Extensibility;
using Aurena.UI;
using Aurena.UI.Common;
using Aurena.UI.Icons;
using Aurena.Workflow.Abstractions;
using Avalonia.Threading;
using IconPacks.Avalonia.PhosphorIcons;
using Microsoft.Extensions.Configuration;
using ReactiveUI;
using ReactiveUI.Avalonia;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Albums;

internal class AlbumsPluginViewModel : MediaLibraryPluginViewModel
{
    private sealed record SortChoice(AlbumSortMode Mode, string Label, string Tooltip, IconDescriptor Icon);

    // The unified Scan tab's PluginName, used to navigate there from the empty-state scan prompt.
    private const string ScanPluginName = "Scan";

    private readonly VirtualizingItemsSource<Models.AlbumSnapshot, AlbumGridItemViewModel, AlbumId> _albums;
    private readonly IMemoryMessageBus _messageBus;
    private static readonly SortChoice[] SortChoices =
    [
        new(AlbumSortMode.Artist, "Artist", "Order albums alphabetically by artist name",
            PackIconPhosphorIconsKind.UserSound),
        new(AlbumSortMode.Album, "Album", "Order albums alphabetically by album title",
            PackIconPhosphorIconsKind.VinylRecord),
        new(AlbumSortMode.Year, "Year", "Order albums by release year", PackIconPhosphorIconsKind.Calendar),
        new(AlbumSortMode.DateAdded, "Date Added", "Order albums by when they were added to the library",
            PackIconPhosphorIconsKind.CalendarPlus)
    ];

    private readonly SortOption[] _sortOptions;
    private readonly Subject<Unit> _sortTrigger = new();
    private readonly TrackListViewModel _trackListViewModel;
    private AlbumSortMode _currentSortMode;

    public AlbumsPluginViewModel(
        IMemoryMessageBus messageBus,
        IMediaPoolService mediaPoolService,
        IWorkflowEngine workflowEngine,
        Func<Models.AlbumSnapshot, AlbumGridItemViewModel> albumGridItemFactory,
        TrackListViewModel trackListViewModel,
        IDispatcher dispatcher,
        IConfiguration configuration,
        IEnumerable<ILibraryScanAction> libraryScanActions)
        : base(mediaPoolService, messageBus, dispatcher)
    {
        _messageBus = messageBus;
        _albums = new VirtualizingItemsSource<Models.AlbumSnapshot, AlbumGridItemViewModel, AlbumId>(
            albumGridItemFactory, a => a.Id, (vm, album) => vm.Album = album);
        _trackListViewModel = trackListViewModel;
        ScanActions = libraryScanActions.Select(a => new LibraryScanActionViewModel(a)).ToList();
        // Empty-state shortcut: jump to the unified Scan tab and start scanning every media pool in
        // one click.
        StartScanCommand = ReactiveCommand.Create(GoToScannerAndScan);

        _sortOptions = SortChoices.Select(choice => new SortOption
        {
            Label = choice.Label,
            Tooltip = choice.Tooltip,
            IconKind = choice.Icon,
            SelectCommand = ReactiveCommand.Create(() => SelectSort(choice.Mode))
        }).ToArray();

        var saved = AlbumSortPreferences.From(configuration);
        SortDescending = saved.Descending;
        _currentSortMode = saved.Mode;
        MarkActiveSortOption();
        _messageBus.Subscribe<AlbumGridBatchLoadedEvent>(AlbumGridBatchLoaded);
        _messageBus.Subscribe<AlbumAddedEvent>(AlbumAdded);
        _messageBus.Subscribe<AlbumUpdatedEvent>(AlbumUpdated);
        _messageBus.Subscribe<AlbumRemovedEvent>(AlbumRemoved);
        _messageBus.Subscribe<AlbumDeleteFailedEvent>(OnAlbumDeleteFailed);
        _messageBus.Subscribe<AlbumRescanCompletedEvent>(OnAlbumRescanCompleted);
        _messageBus.Subscribe<ScopedLoudnessAnalysisCompletedEvent>(OnLoudnessAnalysisCompleted);

        // A scan fetches its own artwork (a node chained onto the scan workflow, §12.4); this tab keeps only the
        // manual "Fetch artwork" affordance, which the sweep view model projects.
        ArtworkSweep = new ArtworkSweepViewModel(messageBus, workflowEngine, dispatcher);
        ArtworkSweep.WhenAnyValue(x => x.IsActive)
            .Subscribe(_ => this.RaisePropertyChanged(nameof(ShowAlbumCount)));

        _albums.CollectionChanged += (_, _) =>
        {
            this.RaisePropertyChanged(nameof(AlbumCount));
            this.RaisePropertyChanged(nameof(AlbumCountLabel));
            this.RaisePropertyChanged(nameof(ShowAlbumCount));
            this.RaisePropertyChanged(nameof(HasAlbums));
        };

        _sortTrigger
            .Throttle(TimeSpan.FromMilliseconds(150))
            .ObserveOn(AvaloniaScheduler.Instance)
            .Subscribe(_ => ApplySort());
    }

    public Interaction<string, Unit> ShowErrorInteraction { get; } = new();

    // The count yields the footer's centre to the artwork-retrieval readout while a sweep runs, and cross-fades
    // back once it ends (the sweep view model's IsActive re-raises this). Only shown when there is a count to give.
    public bool ShowAlbumCount => AlbumCount > 0 && !ArtworkSweep.IsActive;

    public bool HasAlbums => AlbumCount > 0;

    public ReactiveCommand<Unit, Unit> StartScanCommand { get; }

    public IReadOnlyList<LibraryScanActionViewModel> ScanActions { get; }

    public ArtworkSweepViewModel ArtworkSweep { get; }

    public override IconDescriptor Icon => PackIconPhosphorIconsKind.VinylRecord;

    public override string FriendlyName => AlbumsTab.Name;

    public override string PluginName => AlbumsTab.Name;

    public override IPluginDetailsViewModel DetailsViewModel => _trackListViewModel;

    public override IReadOnlyList<SortOption> SortOptions => _sortOptions;

    // Exposed as IList for the grid's ItemsSource binding; the concrete virtualizing collection is
    // held in _albums for the typed mutator calls.
    public IList Albums => _albums;

    public int AlbumCount => _albums.Count;

    public string AlbumCountLabel => $"{AlbumCount} Album{(AlbumCount == 1 ? string.Empty : "s")}";

    public override bool OwnsCollection(TrackCollection collection)
        => collection is Models.Album;

    // Pool presence and any in-flight artwork scan can both change while the tab is hidden, so these
    // re-evaluate on each activation.
    protected override async Task InitialiseAsync()
    {
        await RefreshHasMediaPoolAsync();
        await ArtworkSweep.AdoptInFlightAsync();
    }

    // The library is requested once; streamed batches and the album add/remove subscriptions keep it fresh
    // thereafter.
    protected override Task InitialiseOnceAsync()
    {
        _messageBus.PublishLatest(new MediaLibraryRequestItemsEvent(MediaLibraryIds.AlbumMediaLibraryId), MediaLibraryIds.AlbumMediaLibraryId);
        return Task.CompletedTask;
    }

    private void AlbumGridBatchLoaded(AlbumGridBatchLoadedEvent e)
    {
        OnUi(() =>
        {
            // A fresh full load starts here (ResetTo drops any partial state from an overlapping
            // earlier load); subsequent streamed batches append in order. No VMs are created here —
            // the collection materializes them lazily as the grid realizes visible items.
            if (e.IsInitialBatch)
            {
                _albums.ResetTo(e.Albums);
                // The initial batch is the first load settling (even when empty) — drop the loading gate
                // so the empty-state page can now show the right prompt if the library really is empty.
                IsLibraryLoading = false;
            }
            else
            {
                _albums.AppendRange(e.Albums);
            }

            if (!e.PreSorted)
            {
                _sortTrigger.OnNext(Unit.Default);
            }
        });
    }

    private void AlbumAdded(AlbumAddedEvent e)
    {
        OnUi(() =>
        {
            _albums.Upsert(e.Album);
            _sortTrigger.OnNext(Unit.Default);
        });
    }

    private void AlbumUpdated(AlbumUpdatedEvent e)
    {
        OnUi(() =>
        {
            // Upsert updates the model and any cached VM in place (VM.Album setter raises the bound
            // property changes); a brand-new album is appended and needs a re-sort.
            if (_albums.Upsert(e.Album))
            {
                _sortTrigger.OnNext(Unit.Default);
                return;
            }

            // Refresh artwork only if the VM is currently materialized; an unrealized album picks up
            // the new artwork when it is next realized from the updated model. The open track list
            // refreshes itself — TrackListViewModel.OnAlbumUpdated handles the selected album.
            var cached = _albums.TryGetCachedViewModel(e.Album.Id);
            if (cached?.ArtworkPath is not null)
            {
                cached.ArtworkUpdated();
            }
        });
    }

    private void AlbumRemoved(AlbumRemovedEvent e)
    {
        OnUi(() => _albums.Remove(e.Id));
    }

    // Flash the grid tile to acknowledge a completed rescan. Only a materialized tile can flash (an
    // off-screen album has no VM to bump and nothing on screen to pulse); the open detail header flashes
    // itself via TrackListViewModel's own subscription.
    private void OnAlbumRescanCompleted(AlbumRescanCompletedEvent e)
    {
        OnUi(() => _albums.TryGetCachedViewModel(e.Id)?.FlashArtwork());
    }

    // Flash the grid tile when a per-album loudness analysis finishes — the same acknowledgement a completed
    // rescan gives, for an action whose result is otherwise a badge the user may not be looking at. The event
    // is the engine's generic one, so recognise our own source and read the album id back out of the opaque
    // scope key this plugin itself put there.
    private void OnLoudnessAnalysisCompleted(ScopedLoudnessAnalysisCompletedEvent e)
    {
        if (e.SourceId != AlbumFacetMapper.Source || !AlbumLoudnessRequests.TryAlbumIdFrom(e.ScopeKey, out var albumId))
        {
            return;
        }

        OnUi(() => _albums.TryGetCachedViewModel(albumId)?.FlashArtwork());
    }

    private void OnAlbumDeleteFailed(AlbumDeleteFailedEvent e)
    {
        OnUi(() => ShowErrorInteraction.Handle(e.Message).Subscribe());
    }

    protected override void OnSortDirectionChanged()
    {
        ApplySort();
        _messageBus.Publish(new AlbumSortChangedEvent(_currentSortMode, SortDescending));
    }

    // Sorting orders the Album models (not the VMs) and reorders the virtualized collection, so a
    // full sort never materializes a view model for an off-screen album.
    private void ApplySort()
        => _albums.Reorder(_albums.Items.Order(AlbumSortRules.Comparer(_currentSortMode, SortDescending)).ToList());

    private void SelectSort(AlbumSortMode mode)
    {
        _currentSortMode = mode;
        MarkActiveSortOption();
        ApplySort();
        _messageBus.Publish(new AlbumSortChangedEvent(_currentSortMode, SortDescending));
    }

    private void MarkActiveSortOption()
    {
        for (var i = 0; i < _sortOptions.Length; i++)
        {
            _sortOptions[i].IsActive = SortChoices[i].Mode == _currentSortMode;
        }
    }

    protected override void ScanForMedia()
    {
        GoToScannerAndScan();
    }

    // Scanning is centralised in the Scan tab: navigate there and ask it to start straight away.
    private void GoToScannerAndScan()
    {
        _messageBus.Publish(new RequestPluginTabChangeEvent(ScanPluginName));
        _messageBus.Publish(new StartMediaScanRequestedEvent());
    }
}
