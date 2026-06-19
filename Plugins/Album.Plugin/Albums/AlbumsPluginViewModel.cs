// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections;
using System.Reactive;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using Album.Plugin.Artwork;
using Album.Plugin.Events;
using Album.Plugin.MediaScan;
using Album.Plugin.Search;
using Album.Plugin.Tracks;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.Extensions;
using Aurena.Core.MediaLibrary;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.UI;
using Aurena.UI.Common;
using Aurena.UI.Icons;
using Aurena.UI.Threading;
using Avalonia.Threading;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using ReactiveUI.Avalonia;
using Models = Album.Plugin.Data.Models;
using IconPacks.Avalonia.PhosphorIcons;

namespace Album.Plugin.Albums;

internal class AlbumsPluginViewModel : MediaPluginViewModel
{
    private readonly VirtualizingItemsSource<Models.Album, AlbumGridItemViewModel, AlbumId> _albums;
    private readonly IArtworkService _artworkService;
    private readonly IDispatcher _dispatcher;
    private readonly ILogger<AlbumsPluginViewModel> _logger;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly SearchResultsViewModel _searchResultsViewModel;
    private readonly SortOption[] _sortOptions;
    private readonly Subject<Unit> _sortTrigger = new();
    private readonly TrackListViewModel _trackListViewModel;
    private CancellationTokenSource? _artworkCts;
    private Action _currentSort;
    private string _currentSortMode;
    private bool _initialized;

    public AlbumsPluginViewModel(
        IMemoryMessageBus messageBus,
        IArtworkService artworkService,
        IMediaPoolService mediaPoolService,
        Func<Models.Album, AlbumGridItemViewModel> albumGridItemFactory,
        TrackListViewModel trackListViewModel,
        MediaScanViewModel mediaScanViewModel,
        IDispatcher dispatcher,
        ILogger<AlbumsPluginViewModel> logger,
        IConfiguration configuration,
        IEnumerable<ILibraryScanAction> libraryScanActions,
        SearchResultsViewModel searchResultsViewModel)
    {
        _searchResultsViewModel = searchResultsViewModel;
        _logger = logger;
        _dispatcher = dispatcher;
        _messageBus = messageBus;
        _artworkService = artworkService;
        _mediaPoolService = mediaPoolService;
        _albums = new VirtualizingItemsSource<Models.Album, AlbumGridItemViewModel, AlbumId>(
            albumGridItemFactory, a => a.Id, (vm, album) => vm.Album = album);
        _trackListViewModel = trackListViewModel;
        ScanViewModel = mediaScanViewModel;
        ScanActions = libraryScanActions.Select(a => new LibraryScanActionViewModel(a)).ToList();
        ShowScannerCommand = ReactiveCommand.Create(() => { ShowScanner = true; });
        HideScannerCommand = ReactiveCommand.Create(() => { ShowScanner = false; });
        // Empty-state shortcut: open the scanner and kick the scan off in one click, so the user
        // doesn't have to find and press Start inside the scanner panel.
        StartScanCommand = ReactiveCommand.Create(() =>
        {
            ShowScanner = true;
            ScanViewModel.StartLibraryScanCommand.Execute().Subscribe();
        });
        OpenMediaPoolsCommand = ReactiveCommand.Create(() =>
            _messageBus.Publish(new OpenEditorRequestedEvent("MediaPools")));

        var artist = new SortOption
        {
            Label = "Artist", Tooltip = "Order albums alphabetically by artist name",
            IconKind = PackIconPhosphorIconsKind.UserSound, SelectCommand = null!
        };
        var album = new SortOption
        {
            Label = "Album", Tooltip = "Order albums alphabetically by album title", IconKind = PackIconPhosphorIconsKind.VinylRecord,
            SelectCommand = null!
        };
        var year = new SortOption
        {
            Label = "Year", Tooltip = "Order albums by release year", IconKind = PackIconPhosphorIconsKind.Calendar,
            SelectCommand = null!
        };
        var dateAdded = new SortOption
        {
            Label = "Date Added", Tooltip = "Order albums by when they were added to the library",
            IconKind = PackIconPhosphorIconsKind.CalendarPlus, SelectCommand = null!
        };
        _sortOptions = [artist, album, year, dateAdded];

        var savedSortMode = configuration["Album.Plugin:SortMode"] ?? "Album";
        var savedSortDescending = bool.TryParse(configuration["Album.Plugin:SortDescending"], out var desc) && desc;
        SortDescending = savedSortDescending;

        var (initial, initialSort) = savedSortMode switch
        {
            "Artist" => (artist, (Action)SortByArtist),
            "Year" => (year, SortByYear),
            "DateAdded" => (dateAdded, SortByDateAdded),
            _ => (album, SortByAlbum)
        };
        initial.IsActive = true;
        _currentSort = initialSort;
        _currentSortMode = savedSortMode switch
        {
            "Artist" or "Year" or "DateAdded" => savedSortMode,
            _ => "Album"
        };

        void Select(SortOption selected, Action sort, string mode)
        {
            foreach (var o in _sortOptions)
            {
                o.IsActive = false;
            }

            selected.IsActive = true;
            _currentSort = sort;
            _currentSortMode = mode;
            sort();
            _messageBus.Publish(new AlbumSortChangedEvent(_currentSortMode, SortDescending));
        }

        artist.SelectCommand = ReactiveCommand.Create(() => Select(artist, SortByArtist, "Artist"));
        album.SelectCommand = ReactiveCommand.Create(() => Select(album, SortByAlbum, "Album"));
        year.SelectCommand = ReactiveCommand.Create(() => Select(year, SortByYear, "Year"));
        dateAdded.SelectCommand = ReactiveCommand.Create(() => Select(dateAdded, SortByDateAdded, "DateAdded"));
        _messageBus.Subscribe<AlbumsAddedEvent>(AlbumsAdded);
        _messageBus.Subscribe<AlbumAddedEvent>(AlbumAdded);
        _messageBus.Subscribe<AlbumUpdatedEvent>(AlbumUpdated);
        _messageBus.Subscribe<AlbumRemovedEvent>(AlbumRemoved);
        _messageBus.Subscribe<AlbumDeleteFailedEvent>(OnAlbumDeleteFailed);

        _messageBus.Subscribe<MediaEngineFileScannedEvent>(MediaFileScanned);
        _messageBus.Subscribe<MediaLibraryScanCompletedEvent>(OnLibraryScanCompleted);
        _messageBus.SubscribeAsync<MediaPoolsChangedEvent>(_ => RefreshHasMediaPoolAsync());

        ScanArtworkCommand = ReactiveCommand.Create(StartArtworkScan,
            this.WhenAnyValue(x => x.IsArtworkScanning, s => !s));
        CancelArtworkScanCommand = ReactiveCommand.Create(CancelArtworkScan,
            this.WhenAnyValue(x => x.IsArtworkScanning));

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
            .Subscribe(_ => _currentSort());
    }

    public Interaction<string, Unit> ShowErrorInteraction { get; } = new();

    public MediaScanViewModel ScanViewModel { get; }

    public bool ShowScanner
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(ShowAlbumCount));
        }
    }

    public bool ShowAlbumCount => !ShowScanner && AlbumCount > 0;

    public bool HasAlbums => AlbumCount > 0;

    // Drives the empty page: without a media pool the tab points the user at the Media Pools
    // editor instead of inviting a (futile) scan.
    public bool HasMediaPool
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ReactiveCommand<Unit, Unit> ShowScannerCommand { get; }
    public ReactiveCommand<Unit, Unit> HideScannerCommand { get; }
    public ReactiveCommand<Unit, Unit> StartScanCommand { get; }
    public ReactiveCommand<Unit, Unit> OpenMediaPoolsCommand { get; }

    public IReadOnlyList<LibraryScanActionViewModel> ScanActions { get; }

    public bool IsArtworkScanning
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int ArtworkCurrent
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int ArtworkTotal
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string ArtworkCurrentLabel
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string ArtworkProgressText
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public ReactiveCommand<Unit, Unit> ScanArtworkCommand { get; }
    public ReactiveCommand<Unit, Unit> CancelArtworkScanCommand { get; }

    public override IconDescriptor Icon => PackIconPhosphorIconsKind.VinylRecord;

    public override string FriendlyName => "Albums";

    public override string PluginName => "Albums";

    public override IPluginDetailsViewModel DetailsViewModel => _trackListViewModel;

    public override bool SupportsSearch => true;

    public override ISearchResultsViewModel SearchResultsViewModel => _searchResultsViewModel;

    public override IReadOnlyList<SortOption> SortOptions => _sortOptions;

    // Exposed as IList for the grid's ItemsSource binding; the concrete virtualizing collection is
    // held in _albums for the typed mutator calls.
    public IList Albums => _albums;

    public int AlbumCount => _albums.Count;

    public string AlbumCountLabel => $"{AlbumCount} Album{(AlbumCount == 1 ? string.Empty : "s")}";

    public override bool OwnsCollection(TrackCollection collection)
    {
        return collection is Models.Album;
    }

    protected override async Task InitialiseAsync()
    {
        await RefreshHasMediaPoolAsync();

        if (_initialized)
        {
            return;
        }

        _initialized = true;
        _messageBus.Publish(new MediaLibraryRequestItemsEvent(MediaLibraryIds.AlbumMediaLibraryId));
    }

    private async Task RefreshHasMediaPoolAsync()
    {
        var pools = await _mediaPoolService.GetAllAsync();
        await _dispatcher.InvokeAsync(() => HasMediaPool = pools.Count > 0);
    }

    public override void PerformSearch(string searchterms)
    {
        _albums.ResetTo([]);
        _messageBus.Publish(new MediaLibrarySearchItemsEvent(MediaLibraryIds.AlbumMediaLibraryId, searchterms));
    }

    private void AlbumsAdded(AlbumsAddedEvent e)
    {
        _dispatcher.PostGuarded(_logger, "add albums batch", () =>
        {
            // A fresh full load starts here (ResetTo drops any partial state from an overlapping
            // earlier load); subsequent streamed batches append in order. No VMs are created here —
            // the collection materializes them lazily as the grid realizes visible items.
            if (e.IsInitialBatch)
            {
                _albums.ResetTo(e.Albums);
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
        _dispatcher.PostGuarded(_logger, "add album", () =>
        {
            _albums.Upsert(e.Album);
            _sortTrigger.OnNext(Unit.Default);
        });
    }

    private void AlbumUpdated(AlbumUpdatedEvent e)
    {
        _dispatcher.PostGuarded(_logger, "update album", () =>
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
        _dispatcher.PostGuarded(_logger, "remove album", () => _albums.Remove(e.Id));
    }

    private void OnAlbumDeleteFailed(AlbumDeleteFailedEvent e)
    {
        _dispatcher.Post(() => ShowErrorInteraction.Handle(e.Message).Subscribe());
    }

    private void MediaFileScanned(MediaEngineFileScannedEvent e)
    {
        if (e.FilePath is not null)
        {
            // Delivered off the UI thread; OperationInfo is bound, so marshal the update.
            _dispatcher.Post(() => OperationInfo = e.FilePath);
        }
    }

    protected override void OnSortDirectionChanged()
    {
        _currentSort();
        _messageBus.Publish(new AlbumSortChangedEvent(_currentSortMode, SortDescending));
    }

    // Sorting orders the Album models (not the VMs) and reorders the virtualized collection, so a
    // full sort never materializes a view model for an off-screen album.
    private void SortByAlbum()
    {
        var sorted = _albums.Items
            .OrderByDirection(SortDescending, a => a.SortName, StringComparer.Ordinal)
            .ThenBy(a => a.Year)
            .ToList();

        _albums.Reorder(sorted);
    }

    private void SortByArtist()
    {
        var sorted = _albums.Items
            .OrderByDirection(SortDescending, a => a.ArtistRef?.SortName ?? string.Empty, StringComparer.Ordinal)
            .ThenBy(a => a.Year)
            .ThenBy(a => a.SortName)
            .ToList();

        _albums.Reorder(sorted);
    }

    private void SortByDateAdded()
    {
        var sorted = _albums.Items.OrderByDirection(SortDescending, a => a.DateAdded).ToList();
        _albums.Reorder(sorted);
    }

    private void SortByYear()
    {
        var sorted = _albums.Items.OrderByDirection(SortDescending, a => a.Year).ToList();
        _albums.Reorder(sorted);
    }

    protected override void ScanForMedia()
    {
        _messageBus.Publish(new MediaLibraryScanItemsEvent(MediaLibraryIds.AlbumMediaLibraryId));
    }

    private void OnLibraryScanCompleted(MediaLibraryScanCompletedEvent e)
    {
        if (e.Id == MediaLibraryIds.AlbumMediaLibraryId)
        {
            StartArtworkScan();
        }
    }

    private void StartArtworkScan()
    {
        if (IsArtworkScanning)
        {
            return;
        }

        _ = Task.Run(RunArtworkScanAsync);
    }

    private void CancelArtworkScan()
    {
        _artworkCts?.Cancel();
    }

    private async Task RunArtworkScanAsync()
    {
        _artworkCts = new CancellationTokenSource();
        await _dispatcher.InvokeAsync(() => IsArtworkScanning = true);

        var progress = new Progress<ArtworkScanProgress>(p =>
        {
            _dispatcher.Post(() =>
            {
                ArtworkCurrent = p.Current;
                ArtworkTotal = p.Total;
                ArtworkCurrentLabel = $"{p.Artist} — {p.AlbumName}";
                ArtworkProgressText = $"{p.Current} of {p.Total}";
            });
        });

        try
        {
            await _artworkService.RetrieveAllArtwork(progress, _artworkCts.Token);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Artwork scan failed");
        }
        finally
        {
            await _dispatcher.InvokeAsync(() =>
            {
                IsArtworkScanning = false;
                ArtworkCurrentLabel = string.Empty;
                ArtworkProgressText = string.Empty;
                ArtworkCurrent = 0;
                ArtworkTotal = 0;
            });
            _artworkCts = null;
        }
    }
}