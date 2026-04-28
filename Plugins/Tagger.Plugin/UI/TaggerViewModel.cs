// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Reactive;
using Audora.Core.Events;
using Audora.Core.MediaLibrary;
using Audora.Core.MessageBus;
using Audora.Core.TypedIds;
using Audora.UI;
using Audora.UI.Icons;
using Avalonia.Threading;
using DynamicData;
using Material.Icons;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using Tagger.Plugin.Services;
using Tagger.Plugin.Settings;
using File = TagLib.File;

namespace Tagger.Plugin.UI;

public class TaggerViewModel : MediaPluginViewModel
{
    private readonly FingerprintService _fingerprintService;
    private readonly ILogger<TaggerViewModel> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly TaggerSettings _settings;
    private CancellationTokenSource? _scanCts;

    public TaggerViewModel(
        FingerprintService fingerprintService,
        IMediaPoolService mediaPoolService,
        IMemoryMessageBus messageBus,
        TaggerSettings settings,
        ILogger<TaggerViewModel> logger)
    {
        _fingerprintService = fingerprintService;
        _mediaPoolService = mediaPoolService;
        _messageBus = messageBus;
        _settings = settings;
        _logger = logger;

        ApplyAllPendingCommand = ReactiveCommand.CreateFromTask(ApplyAllPendingAsync,
            this.WhenAnyValue(x => x.IsScanning, s => !s));
        CancelScanCommand = ReactiveCommand.Create(CancelScan,
            this.WhenAnyValue(x => x.IsScanning));
    }

    public override IconDescriptor Icon => MaterialIconKind.Fingerprint;
    public override string FriendlyName => "Tagger";
    public override string PluginName => "Tagger";

    public ObservableCollection<TaggerResultItemViewModel> Results { get; } = [];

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

    public ReactiveCommand<Unit, Unit> ApplyAllPendingCommand { get; }
    public ReactiveCommand<Unit, Unit> CancelScanCommand { get; }

    public override void PerformSearch(string searchTerms) { }
    protected override void ScanForMedia() { }
    protected override void SortByAlbum() { }
    protected override void SortByArtist() { }
    protected override void SortByYear() { }
    protected override void SortByDateAdded() { }

    public void StartLibraryScan()
    {
        _ = Task.Run(RunLibraryScanAsync);
    }

    public void StartAlbumScan(string albumPath, AlbumId albumId)
    {
        _ = Task.Run(async () =>
        {
            await RunDirectoryScanAsync([albumPath]);
            _messageBus.Publish(new RescanAlbumRequestEvent(albumId));
        });
    }

    private async Task RunLibraryScanAsync()
    {
        var pools = await _mediaPoolService.GetAllAsync();
        var roots = pools
            .Where(p => Directory.Exists(p.RootPath))
            .Select(p => p.RootPath)
            .ToList();

        await RunDirectoryScanAsync(roots);
        _messageBus.Publish(new MediaLibraryScanItemsEvent(MediaLibraryIds.AlbumMediaLibraryId));
    }

    private async Task RunDirectoryScanAsync(IReadOnlyList<string> roots)
    {
        CancelScan();
        _scanCts = new CancellationTokenSource();
        var ct = _scanCts.Token;

        var files = roots.SelectMany(CollectAudioFiles).ToList();

        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            Results.Clear();
            Total = files.Count;
            Processed = 0;
            Matched = 0;
            LowConfidenceCount = 0;
            FailedCount = 0;
            PendingCount = 0;
            IsScanning = true;
        });

        try
        {
            var semaphore = new SemaphoreSlim(_settings.ScanParallelism);
            var tasks = files.Select(async filePath =>
            {
                await semaphore.WaitAsync(ct);
                try
                {
                    await ProcessFileAsync(filePath, ct);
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
            _logger.LogInformation("Tagger scan cancelled");
        }
        finally
        {
            await Dispatcher.UIThread.InvokeAsync(() => IsScanning = false);
        }
    }

    private async Task ProcessFileAsync(string filePath, CancellationToken ct)
    {
        var (oldTitle, oldArtist) = ReadCurrentTags(filePath);
        var item = new TaggerResultItemViewModel(filePath, oldTitle, oldArtist, ApplyItemAsync, RejectItem);
        await Dispatcher.UIThread.InvokeAsync(() => Results.Add(item));

        var fp = await _fingerprintService.GetFingerprintAsync(filePath, ct);
        if (fp is null)
        {
            await Dispatcher.UIThread.InvokeAsync(() => { item.Status = TaggerItemStatus.Failed; Processed++; FailedCount++; });
            return;
        }

        var candidates = await _fingerprintService.LookupAcoustIdAsync(fp.Value.Fingerprint, fp.Value.Duration, ct);
        if (candidates.Count == 0)
        {
            await Dispatcher.UIThread.InvokeAsync(() => { item.Status = TaggerItemStatus.NoMatch; Processed++; FailedCount++; });
            return;
        }

        var (mbId, score) = candidates[0];
        var recording = await _fingerprintService.LookupMusicBrainzAsync(mbId, score, ct);
        if (recording is null)
        {
            await Dispatcher.UIThread.InvokeAsync(() => { item.Status = TaggerItemStatus.NoMatch; Processed++; FailedCount++; });
            return;
        }

        if (score >= _settings.MinimumConfidence)
        {
            var written = await _fingerprintService.WriteTagsAsync(filePath, recording);
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                item.Match = recording;
                item.Status = written ? TaggerItemStatus.Applied : TaggerItemStatus.Failed;
                Processed++;
                if (written) Matched++; else FailedCount++;
            });
        }
        else
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                item.Match = recording;
                item.Status = TaggerItemStatus.LowConfidence;
                Processed++;
                LowConfidenceCount++;
                PendingCount++;
            });
        }
    }

    private async Task ApplyItemAsync(TaggerResultItemViewModel item)
    {
        if (item.Match is null)
            return;

        var written = await _fingerprintService.WriteTagsAsync(item.FilePath, item.Match);
        item.Status = written ? TaggerItemStatus.Applied : TaggerItemStatus.Failed;
        if (written) Matched++;
        PendingCount = Math.Max(0, PendingCount - 1);
    }

    private void RejectItem(TaggerResultItemViewModel item)
    {
        item.Status = TaggerItemStatus.Rejected;
        PendingCount = Math.Max(0, PendingCount - 1);
    }

    private async Task ApplyAllPendingAsync()
    {
        var pending = Results.Where(r => r.Status == TaggerItemStatus.LowConfidence).ToList();
        foreach (var item in pending)
            await ApplyItemAsync(item);
    }

    private void CancelScan()
    {
        _scanCts?.Cancel();
        _scanCts = null;
    }

    private static (string Title, string Artist) ReadCurrentTags(string filePath)
    {
        try
        {
            using var tf = File.Create(filePath);
            return (tf?.Tag.Title ?? string.Empty, tf?.Tag.FirstAlbumArtist ?? string.Empty);
        }
        catch
        {
            return (string.Empty, string.Empty);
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
