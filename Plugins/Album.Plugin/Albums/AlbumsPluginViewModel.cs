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
using Audora.Core;
using Audora.Core.Events;
using Audora.Core.Extensions;
using Audora.Core.MediaLibrary;
using Audora.Core.MessageBus;
using Audora.Core.TypedIds;
using Audora.UI;
using Audora.UI.Common;
using Audora.UI.Icons;
using Avalonia.Threading;
using Material.Icons;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using ReactiveUI.Avalonia;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Albums;

public class AlbumsPluginViewModel : MediaPluginViewModel
{
    private readonly VirtualizingAlbumCollection _albums;
    private readonly IArtworkService _artworkService;
    private readonly IDispatcher _dispatcher;
    private readonly ILogger<AlbumsPluginViewModel> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly SortOption[] _sortOptions;
    private readonly Subject<Unit> _sortTrigger = new();
    private readonly TrackListViewModel _trackListViewModel;
    private readonly SearchResultsViewModel _searchResultsViewModel;
    private CancellationTokenSource? _artworkCts;
    private Action _currentSort;
    private string _currentSortMode;
    private bool _initialized;
    private AlbumId? _selectedAlbumId;

    public AlbumsPluginViewModel(
        IMemoryMessageBus messageBus,
        IArtworkService artworkService,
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
        _albums = new VirtualizingAlbumCollection(albumGridItemFactory);
        _trackListViewModel = trackListViewModel;
        ScanViewModel = mediaScanViewModel;
        ScanActions = libraryScanActions.Select(a => new LibraryScanActionViewModel(a)).ToList();
        ShowScannerCommand = ReactiveCommand.Create(() => { ShowScanner = true; });
        HideScannerCommand = ReactiveCommand.Create(() => { ShowScanner = false; });

        var artist = new SortOption
        {
            Label = "Artist", Tooltip = "Order albums alphabetically by artist name",
            IconKind = MaterialIconKind.AccountMusic, SelectCommand = null!
        };
        var album = new SortOption
        {
            Label = "Album", Tooltip = "Order albums alphabetically by album title", IconKind = MaterialIconKind.Album,
            SelectCommand = null!
        };
        var year = new SortOption
        {
            Label = "Year", Tooltip = "Order albums by release year", IconKind = MaterialIconKind.CalendarRange,
            SelectCommand = null!
        };
        var dateAdded = new SortOption
        {
            Label = "Date Added", Tooltip = "Order albums by when they were added to the library",
            IconKind = MaterialIconKind.NewBox, SelectCommand = null!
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
        _messageBus.Subscribe<AlbumsAddedEvent>(AlbumsAdded).BindToApplicationLifetime();
        _messageBus.Subscribe<AlbumAddedEvent>(AlbumAdded).BindToApplicationLifetime();
        _messageBus.Subscribe<AlbumUpdatedEvent>(AlbumUpdated).BindToApplicationLifetime();
        _messageBus.Subscribe<AlbumRemovedEvent>(AlbumRemoved).BindToApplicationLifetime();
        _messageBus.Subscribe<AlbumDeleteFailedEvent>(OnAlbumDeleteFailed).BindToApplicationLifetime();

        _messageBus.Subscribe<MediaEngineFileScannedEvent>(MediaFileScanned).BindToApplicationLifetime();
        _messageBus.Subscribe<MediaBrowserTrackCollectionChangedEvent>(OnTrackCollectionChanged)
            .BindToApplicationLifetime();
        _messageBus.Subscribe<MediaLibraryScanCompletedEvent>(OnLibraryScanCompleted).BindToApplicationLifetime();

        ScanArtworkCommand = ReactiveCommand.Create(StartArtworkScan,
            this.WhenAnyValue(x => x.IsArtworkScanning, s => !s));
        CancelArtworkScanCommand = ReactiveCommand.Create(CancelArtworkScan,
            this.WhenAnyValue(x => x.IsArtworkScanning));

        _albums.CollectionChanged += (_, _) =>
        {
            this.RaisePropertyChanged(nameof(AlbumCount));
            this.RaisePropertyChanged(nameof(ShowAlbumCount));
        };

        _sortTrigger
            .Throttle(TimeSpan.FromMilliseconds(150))
            .ObserveOn(AvaloniaScheduler.Instance)
            .Subscribe(_ => _currentSort())
            .BindToApplicationLifetime();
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

    public ReactiveCommand<Unit, Unit> ShowScannerCommand { get; }
    public ReactiveCommand<Unit, Unit> HideScannerCommand { get; }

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

    public override IconDescriptor Icon => MaterialIconKind.Album;

    public override string FriendlyName => "Albums";

    public override string PluginName => "Albums";

    public override IPluginDetailsViewModel DetailsViewModel => _trackListViewModel;

    public override bool OwnsCollection(Audora.Core.Models.TrackCollection collection) => collection is Models.Album;

    public override bool SupportsSearch => true;

    public override ISearchResultsViewModel SearchResultsViewModel => _searchResultsViewModel;

    public override IReadOnlyList<SortOption> SortOptions => _sortOptions;

    // Exposed as IList for the grid's ItemsSource binding; the concrete virtualizing collection is
    // held in _albums for the typed mutator calls.
    public IList Albums => _albums;

    public int AlbumCount => _albums.Count;

    protected override Task InitialiseAsync()
    {
        if (_initialized)
        {
            return Task.CompletedTask;
        }

        _initialized = true;
        _messageBus.Publish(new MediaLibraryRequestItemsEvent(MediaLibraryIds.AlbumMediaLibraryId));
        return Task.CompletedTask;
    }

    public override void PerformSearch(string searchterms)
    {
        _albums.ResetTo([]);
        _messageBus.Publish(new MediaLibrarySearchItemsEvent(MediaLibraryIds.AlbumMediaLibraryId, searchterms));
    }

    private void PostSafe(string operation, Action body)
    {
        _dispatcher.Post(() =>
        {
            try
            {
                body();
            }
            catch (Exception exception)
            {
                _logger.LogUiOperationFailed(operation, exception);
            }
        });
    }

    private void AlbumsAdded(AlbumsAddedEvent e)
    {
        PostSafe("add albums batch", () =>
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
        PostSafe("add album", () =>
        {
            _albums.Upsert(e.Album);
            _sortTrigger.OnNext(Unit.Default);
        });
    }

    private void AlbumUpdated(AlbumUpdatedEvent e)
    {
        PostSafe("update album", () =>
        {
            // Upsert updates the model and any cached VM in place (VM.Album setter raises the bound
            // property changes); a brand-new album is appended and needs a re-sort.
            if (_albums.Upsert(e.Album))
            {
                _sortTrigger.OnNext(Unit.Default);
                return;
            }

            // Refresh artwork only if the VM is currently materialized; an unrealized album picks up
            // the new artwork when it is next realized from the updated model.
            var cached = _albums.TryGetCachedViewModel(e.Album.Id);
            if (cached?.ArtworkPath is not null)
            {
                cached.ArtworkUpdated();
            }

            if (_selectedAlbumId == e.Album.Id)
            {
                // Re-hydrate from the DB rather than trusting e.Album to carry tracks — the open
                // track list must reflect the saved track set.
                _messageBus.Publish(new OpenAlbumRequestEvent(e.Album.Id));
            }
        });
    }

    private void AlbumRemoved(AlbumRemovedEvent e)
    {
        PostSafe("remove album", () => _albums.Remove(e.Id));
    }

    private void OnAlbumDeleteFailed(AlbumDeleteFailedEvent e)
    {
        _dispatcher.Post(() => ShowErrorInteraction.Handle(e.Message).Subscribe());
    }

    private void OnTrackCollectionChanged(MediaBrowserTrackCollectionChangedEvent e)
    {
        _selectedAlbumId = e.TrackCollection is Models.Album album ? album.Id : null;
    }

    private void MediaFileScanned(MediaEngineFileScannedEvent e)
    {
        if (e.FilePath is not null)
        {
            OperationInfo = e.FilePath;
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
        await Dispatcher.UIThread.InvokeAsync(() => IsArtworkScanning = true);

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
            await Dispatcher.UIThread.InvokeAsync(() =>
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