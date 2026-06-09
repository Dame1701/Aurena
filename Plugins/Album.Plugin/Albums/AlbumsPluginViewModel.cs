// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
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
using DynamicData;
using Material.Icons;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using ReactiveUI.Avalonia;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Albums;

public class AlbumsPluginViewModel : MediaPluginViewModel
{
    private readonly Func<Models.Album, AlbumGridItemViewModel> _albumGridItemFactory;
    private readonly Dictionary<AlbumId, AlbumGridItemViewModel> _albumLookup = new();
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
        _albumGridItemFactory = albumGridItemFactory;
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

        Albums.CollectionChanged += (_, _) =>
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

    public ObservableCollection<AlbumGridItemViewModel> Albums { get; } = [];

    public int AlbumCount => Albums.Count;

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
        Albums.Clear();
        _albumLookup.Clear();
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
            // A fresh full load starts here; drop any partial state from an overlapping earlier load
            // so streamed batches rebuild the grid in order instead of appending out of place.
            if (e.IsInitialBatch)
            {
                Albums.Clear();
                _albumLookup.Clear();
            }

            var newItems = new List<AlbumGridItemViewModel>();
            foreach (var album in e.Albums)
            {
                if (_albumLookup.ContainsKey(album.Id))
                {
                    continue;
                }

                var item = _albumGridItemFactory(album);
                _albumLookup[album.Id] = item;
                newItems.Add(item);
            }

            Albums.AddRange(newItems);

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
            if (!_albumLookup.ContainsKey(e.Album.Id))
            {
                var item = _albumGridItemFactory(e.Album);
                _albumLookup[e.Album.Id] = item;
                Albums.Add(item);
            }

            _sortTrigger.OnNext(Unit.Default);
        });
    }

    private void AlbumUpdated(AlbumUpdatedEvent e)
    {
        PostSafe("update album", () =>
        {
            if (!_albumLookup.TryGetValue(e.Album.Id, out var existingAlbum))
            {
                var item = _albumGridItemFactory(e.Album);
                _albumLookup[e.Album.Id] = item;
                Albums.Add(item);
                _sortTrigger.OnNext(Unit.Default);
                return;
            }

            existingAlbum.Album = e.Album;

            if (existingAlbum.ArtworkPath is not null)
            {
                existingAlbum.ArtworkUpdated();
            }

            if (_selectedAlbumId == e.Album.Id)
            {
                _messageBus.Publish(new MediaBrowserTrackCollectionChangedEvent(e.Album));
            }
        });
    }

    private void AlbumRemoved(AlbumRemovedEvent e)
    {
        PostSafe("remove album", () =>
        {
            if (_albumLookup.Remove(e.Id, out var existingAlbum))
            {
                Albums.Remove(existingAlbum);
            }
        });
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

    private void SortByAlbum()
    {
        var sortedAlbums = Albums
            .OrderByDirection(SortDescending, a => a.Album.SortName, StringComparer.Ordinal)
            .ThenBy(a => a.Album.Year)
            .ToList();

        UpdateAlbumList(sortedAlbums);
    }

    private void SortByArtist()
    {
        var sortedAlbums = Albums
            .OrderByDirection(SortDescending, a => a.Album.ArtistRef?.SortName ?? string.Empty, StringComparer.Ordinal)
            .ThenBy(a => a.Album.Year)
            .ThenBy(a => a.Album.SortName)
            .ToList();

        UpdateAlbumList(sortedAlbums);
    }

    private void SortByDateAdded()
    {
        var sortedAlbums = Albums.OrderByDirection(SortDescending, a => a.Album.DateAdded).ToList();
        UpdateAlbumList(sortedAlbums);
    }

    private void SortByYear()
    {
        var sortedAlbums = Albums.OrderByDirection(SortDescending, a => a.Album.Year).ToList();
        UpdateAlbumList(sortedAlbums);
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

    private void UpdateAlbumList(List<AlbumGridItemViewModel> albums)
    {
        Albums.Clear();
        Albums.AddRange(albums);
        this.RaisePropertyChanged(nameof(Albums));
    }
}