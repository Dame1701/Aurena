// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Reactive;
using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;
using Aurena.Core.MessageBus;
using Aurena.UI.Common;
using Avalonia.Threading;
using ReactiveUI;

namespace RetroFormats.Plugin.Library;

internal record ScannedRetroEntry(
    string Name,
    string PoolName,
    string RelativePath,
    MediaScanItemStatus Status,
    bool IsAlternate);

internal sealed class RetroScanViewModel : ReactiveObject
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly IDispatcher _dispatcher;

    public RetroScanViewModel(IMemoryMessageBus messageBus, IDispatcher dispatcher)
    {
        _messageBus = messageBus;
        _dispatcher = dispatcher;

        StartScanCommand = ReactiveCommand.Create(StartScan,
            this.WhenAnyValue(x => x.IsScanning, s => !s));
        CancelScanCommand = ReactiveCommand.Create(CancelScan,
            this.WhenAnyValue(x => x.IsScanning, x => x.IsCancelling,
                (scanning, cancelling) => scanning && !cancelling));

        // Reset on the authoritative "scan beginning" signal (not just the command) so a scan started
        // elsewhere still clears the previous run's found-list and counters.
        _messageBus.Subscribe<RetroScanStartedEvent>(e => _dispatcher.Post(() =>
        {
            Total = e.Total;
            Processed = 0;
            CollectionsFound = 0;
            ScannedCollections.Clear();
        }));

        _messageBus.Subscribe<RetroFileScannedEvent>(_ =>
            _dispatcher.Post(() => Processed++));

        _messageBus.Subscribe<RetroCollectionFoundEvent>(e =>
            AddEntry(e.Name, e.PoolName, e.RelativePath, MediaScanItemStatus.Added));

        _messageBus.Subscribe<RetroCollectionUpdatedEvent>(e =>
            AddEntry(e.Name, e.PoolName, e.RelativePath, MediaScanItemStatus.Updated));

        _messageBus.Subscribe<RetroLibraryScanCompletedEvent>(e =>
            _dispatcher.Post(() =>
            {
                IsScanning = e.IsScanning;
                if (!IsScanning)
                {
                    IsCancelling = false;
                }
            }));
    }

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

    public int CollectionsFound
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasScannedCollections));
        }
    }

    public bool HasScannedCollections => CollectionsFound > 0;

    public ObservableCollection<ScannedRetroEntry> ScannedCollections { get; } = new();

    public ReactiveCommand<Unit, Unit> StartScanCommand { get; }
    public ReactiveCommand<Unit, Unit> CancelScanCommand { get; }

    private void StartScan()
    {
        // The counters and found-list reset when the scan announces itself (RetroScanStartedEvent).
        IsScanning = true;
        IsCancelling = false;
        _messageBus.Publish(new MediaLibraryScanItemsEvent(MediaLibraryIds.RetroMediaLibraryId));
    }

    private void CancelScan()
    {
        IsCancelling = true;
        _messageBus.Publish(new CancelLibraryScanEvent(MediaLibraryIds.RetroMediaLibraryId));
    }

    private void AddEntry(string name, string poolName, string relativePath, MediaScanItemStatus status)
    {
        _dispatcher.Post(() =>
        {
            var isAlternate = ScannedCollections.Count % 2 != 0;
            CollectionsFound++;
            ScannedCollections.Add(new ScannedRetroEntry(name, poolName, relativePath, status, isAlternate));
        });
    }
}
