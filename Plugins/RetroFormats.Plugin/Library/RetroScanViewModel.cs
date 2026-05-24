// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive;
using Audora.Core.Events;
using Audora.Core.MediaLibrary;
using Audora.Core.MessageBus;
using Avalonia.Threading;
using ReactiveUI;

namespace RetroFormats.Plugin.Library;

internal sealed class RetroScanViewModel : ReactiveObject
{
    private readonly IMemoryMessageBus _messageBus;

    public RetroScanViewModel(IMemoryMessageBus messageBus)
    {
        _messageBus = messageBus;

        StartScanCommand = ReactiveCommand.Create(StartScan,
            this.WhenAnyValue(x => x.IsScanning, s => !s));
        CancelScanCommand = ReactiveCommand.Create(CancelScan,
            this.WhenAnyValue(x => x.IsScanning));

        _messageBus.Subscribe<RetroScanStartedEvent>(e => Dispatcher.UIThread.Post(() =>
        {
            Total = e.Total;
            Processed = 0;
            CollectionsFound = 0;
        })).BindToApplicationLifetime();

        _messageBus.Subscribe<RetroFileScannedEvent>(_ =>
            Dispatcher.UIThread.Post(() => Processed++)).BindToApplicationLifetime();

        _messageBus.Subscribe<RetroCollectionFoundEvent>(_ =>
            Dispatcher.UIThread.Post(() => CollectionsFound++)).BindToApplicationLifetime();

        _messageBus.Subscribe<RetroLibraryScanCompletedEvent>(e =>
            Dispatcher.UIThread.Post(() => IsScanning = e.IsScanning)).BindToApplicationLifetime();
    }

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

    public int CollectionsFound
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ReactiveCommand<Unit, Unit> StartScanCommand { get; }
    public ReactiveCommand<Unit, Unit> CancelScanCommand { get; }

    private void StartScan()
    {
        IsScanning = true;
        Processed = 0;
        CollectionsFound = 0;
        Total = 0;
        _messageBus.Publish(new MediaLibraryScanItemsEvent(MediaLibraryIds.RetroMediaLibraryId));
    }

    private void CancelScan()
    {
        _messageBus.Publish(new CancelLibraryScanEvent(MediaLibraryIds.RetroMediaLibraryId));
    }
}
