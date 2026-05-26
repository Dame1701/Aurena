// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive;
using Album.Plugin.Albums;
using Album.Plugin.Events;
using Audora.Core.Events;
using Audora.Core.MediaLibrary;
using Audora.Core.MessageBus;
using Audora.UI;
using Audora.UI.Icons;
using Avalonia.Threading;
using Material.Icons;
using ReactiveUI;

namespace Album.Plugin.MediaScan;

public class MediaScanViewModel : MediaPluginViewModel
{
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;

    public MediaScanViewModel(
        IMediaPoolService mediaPoolService,
        IMemoryMessageBus messageBus)
    {
        _mediaPoolService = mediaPoolService;
        _messageBus = messageBus;

        CancelScanCommand = ReactiveCommand.Create(CancelScan,
            this.WhenAnyValue(x => x.IsScanning));
        StartLibraryScanCommand = ReactiveCommand.Create(StartLibraryScan,
            this.WhenAnyValue(x => x.IsScanning, scanning => !scanning));

        _messageBus.Subscribe<MediaEngineFileScannedEvent>(OnFileScanned).BindToApplicationLifetime();
        _messageBus.Subscribe<AlbumAddedEvent>(_ => Dispatcher.UIThread.Post(() => AlbumsFound++))
            .BindToApplicationLifetime();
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
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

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
                Dispatcher.UIThread.Post(() =>
                    ErrorMessage = "No media pools configured. Add one in Settings → Media Pools.");
                return;
            }

            var validPools = pools.Where(p => Directory.Exists(p.RootPath)).ToList();

            if (validPools.Count == 0)
            {
                Dispatcher.UIThread.Post(() =>
                    ErrorMessage =
                        "No media pool directories are accessible. Check the paths in Settings → Media Pools.");
                return;
            }

            var total = validPools.Sum(p => CollectAudioFiles(p.RootPath).Count());

            Dispatcher.UIThread.Post(() =>
            {
                ErrorMessage = string.Empty;
                Total = total;
                Processed = 0;
                AlbumsFound = 0;
                IsScanning = true;
            });

            _messageBus.Publish(new MediaLibraryScanItemsEvent(MediaLibraryIds.AlbumMediaLibraryId));
        });
    }

    private void OnFileScanned(MediaEngineFileScannedEvent e)
    {
        if (e.FilePath is null)
        {
            Dispatcher.UIThread.Post(() => IsScanning = false);
        }
        else
        {
            Dispatcher.UIThread.Post(() => Processed++);
        }
    }

    private void CancelScan()
    {
        _messageBus.Publish(new CancelLibraryScanEvent(MediaLibraryIds.AlbumMediaLibraryId));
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