// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Reactive;
using Album.Plugin.Metadata;
using Audora.Core.Events;
using Audora.Core.MediaLibrary;
using Audora.Core.MessageBus;
using Audora.UI;
using Audora.UI.Icons;
using Avalonia.Threading;
using Material.Icons;
using Microsoft.Extensions.Logging;
using ReactiveUI;

namespace Album.Plugin.MediaScan;

public class MediaScanViewModel : MediaPluginViewModel
{
    private const int MaxParallelScans = 4;

    private readonly IAlbumAssemblyService _assemblyService;
    private readonly ITrackIdentificationService _identificationService;
    private readonly ObservableAsPropertyHelper<bool> _isBusy;
    private readonly ILogger<MediaScanViewModel> _logger;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly AcoustIdSettings _settings;
    private CancellationTokenSource? _scanCts;

    public MediaScanViewModel(
        ITrackIdentificationService identificationService,
        IAlbumAssemblyService assemblyService,
        IMediaPoolService mediaPoolService,
        IMemoryMessageBus messageBus,
        AcoustIdSettings settings,
        ILogger<MediaScanViewModel> logger)
    {
        _identificationService = identificationService;
        _assemblyService = assemblyService;
        _mediaPoolService = mediaPoolService;
        _messageBus = messageBus;
        _settings = settings;
        _logger = logger;

        _isBusy = this.WhenAnyValue(x => x.IsScanning, x => x.IsSweeping, (s, sw) => s || sw)
            .ToProperty(this, x => x.IsBusy);

        var notScanning = this.WhenAnyValue(x => x.IsScanning, s => !s);
        ApplyAllPendingCommand = ReactiveCommand.CreateFromTask(ApplyAllPendingAsync, notScanning);
        CancelScanCommand = ReactiveCommand.Create(CancelScan,
            this.WhenAnyValue(x => x.IsBusy));
        StartLibraryScanCommand = ReactiveCommand.Create(StartLibraryScan,
            this.WhenAnyValue(x => x.IsBusy, busy => !busy));
    }

    public override IconDescriptor Icon => MaterialIconKind.FolderMusic;
    public override string FriendlyName => "Media Management";
    public override string PluginName => "Albums";

    public bool IsBusy => _isBusy.Value;

    public bool HasApiKey => !string.IsNullOrWhiteSpace(_settings.ApiKey);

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

    private void StartLibraryScan()
    {
        _ = Task.Run(RunLibraryScanAsync);
    }

    private async Task RunLibraryScanAsync()
    {
        var pools = await _mediaPoolService.GetAllAsync();
        var validPools = pools.Where(p => Directory.Exists(p.RootPath)).ToList();

        var files = validPools
            .SelectMany(p => CollectAudioFiles(p.RootPath).Select(f => (Pool: p, Path: f)))
            .ToList();

        var ct = BeginScan();

        try
        {
            await RunScanAsync(files, ct);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            IsSweeping = true;
            SweepStatusMessage = "Starting album assembly...";
        });

        var progress = new Progress<string>(msg =>
            Dispatcher.UIThread.Post(() => SweepStatusMessage = msg));

        var partials = await _assemblyService.RunSweepAsync(progress, ct);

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

    // Cancels any running scan and returns a fresh token for the next one.
    private CancellationToken BeginScan()
    {
        CancelScan();
        _identificationService.ClearCache();
        _scanCts = new CancellationTokenSource();
        return _scanCts.Token;
    }

    private async Task RunScanAsync(IReadOnlyList<(MediaPoolItem Pool, string Path)> files,
        CancellationToken ct)
    {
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
            await Parallel.ForEachAsync(files,
                new ParallelOptions { MaxDegreeOfParallelism = MaxParallelScans, CancellationToken = ct },
                async (entry, token) =>
                    await ProcessEntryAsync(entry.Path, entry.Pool, token));
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("Media scan cancelled");
            throw;
        }
        finally
        {
            await Dispatcher.UIThread.InvokeAsync(() => IsScanning = false);
        }
    }

    private async Task ProcessEntryAsync(string filePath, MediaPoolItem pool, CancellationToken ct)
    {
        var status = await _identificationService.IndexFileAsync(filePath, pool, ct);

        ct.ThrowIfCancellationRequested();

        Dispatcher.UIThread.Post(() =>
        {
            Processed++;
            switch (status)
            {
                case FileIndexStatus.FromSidecar:
                    Matched++;
                    break;
                case FileIndexStatus.Failed:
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
        _messageBus.Publish(new CancelLibraryScanEvent(MediaLibraryIds.AlbumMediaLibraryId));
        var cts = _scanCts;
        _scanCts = null;
        if (cts != null)
        {
            // Cancel on a thread pool thread — Cancel() synchronously invokes all registered CT
            // callbacks, which with thousands of queued semaphore waiters would block the UI thread.
            _ = Task.Run(() =>
            {
                cts.Cancel();
                cts.Dispose();
            });
        }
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