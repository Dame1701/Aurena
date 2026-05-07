// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Reactive;
using Album.Plugin.Services;
using Album.Plugin.Settings;
using Audora.Core.Events;
using Audora.Core.MediaLibrary;
using Audora.Core.MessageBus;
using Audora.Core.TypedIds;
using Audora.UI;
using Audora.UI.Icons;
using Avalonia.Threading;
using Material.Icons;
using Microsoft.Extensions.Logging;
using ReactiveUI;

namespace Album.Plugin.UI;

public class MediaScanViewModel : MediaPluginViewModel
{
    private readonly AlbumAssemblyService _assemblyService;
    private readonly ILogger<MediaScanViewModel> _logger;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly MediaScanSettings _settings;
    private readonly TrackScanService _trackScanService;
    private CancellationTokenSource? _scanCts;

    public MediaScanViewModel(
        TrackScanService trackScanService,
        AlbumAssemblyService assemblyService,
        IMediaPoolService mediaPoolService,
        IMemoryMessageBus messageBus,
        MediaScanSettings settings,
        ILogger<MediaScanViewModel> logger)
    {
        _trackScanService = trackScanService;
        _assemblyService = assemblyService;
        _mediaPoolService = mediaPoolService;
        _messageBus = messageBus;
        _settings = settings;
        _logger = logger;

        var notScanning = this.WhenAnyValue(x => x.IsScanning, s => !s);
        ApplyAllPendingCommand = ReactiveCommand.CreateFromTask(ApplyAllPendingAsync, notScanning);
        CancelScanCommand = ReactiveCommand.Create(CancelScan, this.WhenAnyValue(x => x.IsScanning));
        StartLibraryScanCommand = ReactiveCommand.Create(StartLibraryScan,
            this.WhenAnyValue(x => x.IsScanning, scanning => !scanning));
    }

    public override IconDescriptor Icon => MaterialIconKind.FolderMusic;
    public override string FriendlyName => "Media Management";
    public override string PluginName => "Albums";

    public bool HasApiKey => !string.IsNullOrWhiteSpace(_settings.AcoustIdApiKey);

    public bool ForceRescan
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ObservableCollection<MediaScanResultItemViewModel> Results { get; } = [];

    public bool IsScanning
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

    public int Matched
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int LowConfidenceCount
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int FailedCount
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int PendingCount
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int SweepPendingCount
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsSweeping
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string SweepStatusMessage
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public ReactiveCommand<Unit, Unit> StartLibraryScanCommand { get; }
    public ReactiveCommand<Unit, Unit> ApplyAllPendingCommand { get; }
    public ReactiveCommand<Unit, Unit> CancelScanCommand { get; }

    public override void PerformSearch(string searchTerms)
    {
    }

    protected override void ScanForMedia()
    {
    }

    protected override void SortByAlbum()
    {
    }

    protected override void SortByArtist()
    {
    }

    protected override void SortByYear()
    {
    }

    protected override void SortByDateAdded()
    {
    }

    private void StartLibraryScan()
    {
        _ = Task.Run(RunLibraryScanAsync);
    }

    public void StartAlbumScan(string albumPath, AlbumId albumId, bool forceRescan = false)
    {
        _ = Task.Run(async () =>
        {
            var files = CollectAudioFiles(albumPath)
                .Select(f => (Pool: (MediaPoolItem)null!, Path: f))
                .ToList();
            await RunScanAsync(files, forceRescan);
            _messageBus.Publish(new AlbumReindexRequestEvent(albumId));
        });
    }

    public void ScanTracks(IReadOnlyList<string> absolutePaths, MediaPoolItem? pool = null,
        bool forceRescan = false, AlbumId? albumId = null)
    {
        _ = Task.Run(async () =>
        {
            var files = absolutePaths
                .Select(f => (Pool: pool!, Path: f))
                .ToList();
            await RunScanAsync(files, forceRescan);
            if (albumId.HasValue)
            {
                _messageBus.Publish(new AlbumReindexRequestEvent(albumId.Value));
            }
        });
    }

    private async Task RunLibraryScanAsync()
    {
        var pools = await _mediaPoolService.GetAllAsync();
        var validPools = pools.Where(p => Directory.Exists(p.RootPath)).ToList();

        var files = validPools
            .SelectMany(p => CollectAudioFiles(p.RootPath).Select(f => (Pool: p, Path: f)))
            .ToList();

        await RunScanAsync(files);

        await Dispatcher.UIThread.InvokeAsync(() => SweepStatusMessage = "Starting album assembly...");

        var progress = new Progress<string>(msg =>
            Dispatcher.UIThread.Post(() => SweepStatusMessage = msg));

        var partials = await _assemblyService.RunSweepAsync(progress, CancellationToken.None);

        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            IsSweeping = false;
            SweepPendingCount = partials.Count;
            SweepStatusMessage = partials.Count == 0
                ? "Album assembly complete."
                : $"Album assembly complete — {partials.Count} group(s) need review.";
        });

        _messageBus.Publish(new MediaLibraryRequestItemsEvent(MediaLibraryIds.AlbumMediaLibraryId));
    }

    private async Task RunScanAsync(IReadOnlyList<(MediaPoolItem Pool, string Path)> files,
        bool forceRescan = false)
    {
        CancelScan();
        _trackScanService.ClearCache();
        _scanCts = new CancellationTokenSource();
        var ct = _scanCts.Token;

        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            Results.Clear();
            Total = files.Count;
            Processed = 0;
            Matched = 0;
            LowConfidenceCount = 0;
            FailedCount = 0;
            PendingCount = 0;
            SweepPendingCount = 0;
            IsScanning = true;
        });

        try
        {
            var semaphore = new SemaphoreSlim(_settings.ScanParallelism);
            var tasks = files.Select(async entry =>
            {
                await semaphore.WaitAsync(ct);
                try
                {
                    await ProcessEntryAsync(entry.Path, entry.Pool, forceRescan || ForceRescan, ct);
                }
                finally
                {
                    semaphore.Release();
                }
            });

            await Task.WhenAll(tasks);
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("Media scan cancelled");
        }
        finally
        {
            await Dispatcher.UIThread.InvokeAsync(() => IsScanning = false);
        }
    }

    private async Task ProcessEntryAsync(string filePath, MediaPoolItem? pool, bool forceRescan,
        CancellationToken ct)
    {
        var result = await _trackScanService.IdentifyFileAsync(filePath, pool, forceRescan, ct);

        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            var item = new MediaScanResultItemViewModel(
                filePath, result.TagTitle, result.TagArtist, ApplyItemAsync, RejectItem);

            item.Match = result.Recording;
            item.Status = result.Status switch
            {
                FileScanStatus.Matched => MediaScanItemStatus.Applied,
                FileScanStatus.LowConfidence => MediaScanItemStatus.LowConfidence,
                FileScanStatus.Failed => MediaScanItemStatus.Failed,
                _ => MediaScanItemStatus.NoMatch
            };

            Results.Add(item);
            Processed++;

            switch (result.Status)
            {
                case FileScanStatus.Matched:
                    Matched++;
                    break;
                case FileScanStatus.LowConfidence:
                    LowConfidenceCount++;
                    PendingCount++;
                    break;
                case FileScanStatus.NoMatch:
                case FileScanStatus.Failed:
                    FailedCount++;
                    break;
            }
        });
    }

    private Task ApplyItemAsync(MediaScanResultItemViewModel item)
    {
        if (item.Match is null)
        {
            return Task.CompletedTask;
        }

        _messageBus.Publish(new TrackFingerprintedEvent(item.FilePath, item.Match.MbRecordingId));
        item.Status = MediaScanItemStatus.Applied;
        Matched++;
        PendingCount = Math.Max(0, PendingCount - 1);
        return Task.CompletedTask;
    }

    private void RejectItem(MediaScanResultItemViewModel item)
    {
        item.Status = MediaScanItemStatus.Rejected;
        PendingCount = Math.Max(0, PendingCount - 1);
    }

    private async Task ApplyAllPendingAsync()
    {
        var pending = Results.Where(r => r.Status == MediaScanItemStatus.LowConfidence).ToList();
        foreach (var item in pending)
        {
            await ApplyItemAsync(item);
        }
    }

    private void CancelScan()
    {
        _scanCts?.Cancel();
        _scanCts = null;
    }

    private static IEnumerable<string> CollectAudioFiles(string root)
    {
        return Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Where(f =>
            {
                var ext = Path.GetExtension(f).ToLowerInvariant();
                return ext is ".mp3" or ".flac" or ".ogg" or ".m4a" or ".aac" or ".wav" or ".wma" or ".opus";
            });
    }
}
