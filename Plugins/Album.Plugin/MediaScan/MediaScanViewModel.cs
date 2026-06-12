// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Reactive;
using Album.Plugin.Events;
using Audora.Core;
using Audora.Core.Events;
using Audora.Core.MediaLibrary;
using Audora.Core.MessageBus;
using Audora.UI;
using Audora.UI.Icons;
using Audora.UI.Threading;
using Avalonia.Threading;
using Material.Icons;
using ReactiveUI;

namespace Album.Plugin.MediaScan;

internal record ScannedAlbumEntry(
    string Name,
    string Artist,
    int TrackCount,
    string PoolName,
    string RelativePath,
    bool IsAlternate);

internal class MediaScanViewModel : MediaPluginViewModel
{
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IDispatcher _dispatcher;

    public MediaScanViewModel(
        IMediaPoolService mediaPoolService,
        IMemoryMessageBus messageBus,
        IDispatcher dispatcher)
    {
        _mediaPoolService = mediaPoolService;
        _messageBus = messageBus;
        _dispatcher = dispatcher;

        CancelScanCommand = ReactiveCommand.Create(CancelScan,
            this.WhenAnyValue(x => x.IsScanning, x => x.IsCancelling,
                (scanning, cancelling) => scanning && !cancelling));
        StartLibraryScanCommand = ReactiveCommand.Create(StartLibraryScan,
            this.WhenAnyValue(x => x.IsScanning, scanning => !scanning));

        _messageBus.Subscribe<MediaEngineFileScannedEvent>(OnFileScanned).BindToApplicationLifetime();
        _messageBus.Subscribe<AlbumAddedEvent>(OnAlbumAdded).BindToApplicationLifetime();
    }

    public override IconDescriptor Icon => MaterialIconKind.FolderMusic;
    public override string FriendlyName => "Media Management";
    public override string PluginName => "Albums";

    public bool IsBusy => IsScanning;

    public bool IsScanning
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsCancelling
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int Total
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int Processed
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int AlbumsFound
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasScannedAlbums));
        }
    }

    public bool HasScannedAlbums => AlbumsFound > 0;

    public ObservableCollection<ScannedAlbumEntry> ScannedAlbums { get; } = new();

    public string ErrorMessage
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public ReactiveCommand<Unit, Unit> StartLibraryScanCommand { get; }
    public ReactiveCommand<Unit, Unit> CancelScanCommand { get; }

    public override void PerformSearch(string searchTerms)
    {
    }

    protected override void ScanForMedia()
    {
        StartLibraryScan();
    }

    private void StartLibraryScan()
    {
        _ = Task.Run(async () =>
        {
            var pools = await _mediaPoolService.GetAllAsync();

            if (pools.Count == 0)
            {
                _dispatcher.Post(() =>
                    ErrorMessage = "No media pools configured. Add one in Settings → Media Pools.");
                return;
            }

            var validPools = pools.Where(p => Directory.Exists(p.RootPath)).ToList();

            if (validPools.Count == 0)
            {
                _dispatcher.Post(() =>
                    ErrorMessage =
                        "No media pool directories are accessible. Check the paths in Settings → Media Pools.");
                return;
            }

            var total = validPools.Sum(p => CollectAudioFiles(p.RootPath).Count());

            _dispatcher.Post(() =>
            {
                ErrorMessage = string.Empty;
                Total = total;
                Processed = 0;
                AlbumsFound = 0;
                IsScanning = true;
                ScannedAlbums.Clear();
            });

            _messageBus.Publish(new MediaLibraryScanItemsEvent(MediaLibraryIds.AlbumMediaLibraryId));
        });
    }

    private void OnAlbumAdded(AlbumAddedEvent e)
    {
        var poolRoot = e.Album.MediaPool?.RootPath ?? string.Empty;
        var dirPath = e.Album.DirectoryPath;
        var relativePath = !string.IsNullOrEmpty(poolRoot)
            ? FileUtilities.ToRelativePath(poolRoot, dirPath)
            : dirPath;

        var entry = new ScannedAlbumEntry(
            e.Album.Name,
            e.Album.Artist,
            e.Album.Tracks.Count,
            e.Album.MediaPool?.Name ?? string.Empty,
            relativePath,
            false);

        _dispatcher.Post(() =>
        {
            var isAlternate = ScannedAlbums.Count % 2 != 0;
            AlbumsFound++;
            ScannedAlbums.Add(entry with { IsAlternate = isAlternate });
        });
    }

    private void OnFileScanned(MediaEngineFileScannedEvent e)
    {
        if (e.FilePath is null)
        {
            _dispatcher.Post(() =>
            {
                IsScanning = false;
                IsCancelling = false;
            });
        }
        else
        {
            _dispatcher.Post(() => Processed++);
        }
    }

    private void CancelScan()
    {
        IsCancelling = true;
        _messageBus.Publish(new CancelLibraryScanEvent(MediaLibraryIds.AlbumMediaLibraryId));
    }

    private static IEnumerable<string> CollectAudioFiles(string root)
    {
        // IgnoreInaccessible keeps a single unreadable subdirectory from aborting the whole
        // enumeration (which would undercount the scan total against what the walker processes).
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true
        };

        return Directory.EnumerateFiles(root, "*", options)
            .Where(FileTypes.IsMusicFile);
    }
}