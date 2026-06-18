// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Reactive;
using Album.Plugin.Events;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;
using Aurena.Core.MessageBus;
using Aurena.UI;
using Aurena.UI.Common;
using Aurena.UI.Icons;
using Avalonia.Threading;
using ReactiveUI;
using IconPacks.Avalonia.PhosphorIcons;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.MediaScan;

internal record ScannedAlbumEntry(
    string Name,
    string Artist,
    int TrackCount,
    string PoolName,
    string RelativePath,
    MediaScanItemStatus Status,
    bool IsAlternate);

internal class MediaScanViewModel : MediaPluginViewModel
{
    private readonly IDispatcher _dispatcher;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;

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

        _messageBus.Subscribe<MediaEngineFileScannedEvent>(OnFileScanned);
        _messageBus.Subscribe<AlbumAddedEvent>(OnAlbumAdded);
        _messageBus.Subscribe<AlbumUpdatedEvent>(OnAlbumUpdated);
    }

    public override IconDescriptor Icon => PackIconPhosphorIconsKind.Folder;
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
            try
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
            }
            catch (Exception ex)
            {
                // Surface the failure rather than faulting the task silently — IsScanning was never set,
                // so the scan simply never started and the user would otherwise see nothing happen.
                _dispatcher.Post(() => ErrorMessage = $"Could not start the scan: {ex.Message}");
            }
        });
    }

    private void OnAlbumAdded(AlbumAddedEvent e) => AddScannedAlbum(e.Album, MediaScanItemStatus.Added);

    private void OnAlbumUpdated(AlbumUpdatedEvent e)
    {
        // AlbumUpdatedEvent also fires outside scanning (editor saves, artwork, duration fix); only
        // surface updates that the in-progress scan turned up. The scan only republishes it when the
        // album genuinely changed, so a clean re-scan never floods the list.
        if (!IsScanning)
        {
            return;
        }

        AddScannedAlbum(e.Album, MediaScanItemStatus.Updated);
    }

    private void AddScannedAlbum(Models.Album album, MediaScanItemStatus status)
    {
        var poolRoot = album.MediaPool?.RootPath ?? string.Empty;
        var dirPath = album.DirectoryPath;
        var relativePath = !string.IsNullOrEmpty(poolRoot)
            ? FileUtilities.ToRelativePath(poolRoot, dirPath)
            : dirPath;

        var entry = new ScannedAlbumEntry(
            album.Name,
            album.Artist,
            album.Tracks.Count,
            album.MediaPool?.Name ?? string.Empty,
            relativePath,
            status,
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

                if (e.Errors is { Count: > 0 })
                {
                    ErrorMessage = FormatScanErrors(e.Errors);
                }
            });
        }
        else
        {
            _dispatcher.Post(() => Processed++);
        }
    }

    // Keep the banner readable: a full library scan can collect one error per unreadable file, so show a
    // count plus the first few rather than a wall of text.
    private static string FormatScanErrors(IReadOnlyList<string> errors)
    {
        const int maxShown = 5;
        var heading = errors.Count == 1
            ? "Scan finished with 1 problem:"
            : $"Scan finished with {errors.Count} problems:";
        var shown = string.Join("\n", errors.Take(maxShown));
        return errors.Count > maxShown
            ? $"{heading}\n{shown}\n…and {errors.Count - maxShown} more (see the log)."
            : $"{heading}\n{shown}";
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