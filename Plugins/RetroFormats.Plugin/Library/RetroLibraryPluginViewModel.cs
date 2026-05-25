// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Reactive;
using Audora.Core;
using Audora.Core.Abstractions;
using Audora.Core.Events;
using Audora.Core.MediaLibrary;
using Audora.Core.MessageBus;
using Audora.UI;
using Audora.UI.Icons;
using Avalonia.Threading;
using Material.Icons;
using Microsoft.Extensions.DependencyInjection;
using ReactiveUI;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Scan;

namespace RetroFormats.Plugin.Library;

internal sealed class RetroLibraryPluginViewModel : MediaPluginViewModel
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly RetroScanService _scanService;
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly RetroTrackListViewModel _trackListViewModel;

    public RetroLibraryPluginViewModel(
        IMemoryMessageBus messageBus,
        RetroScanService scanService,
        RetroScanViewModel scanViewModel,
        RetroTrackListViewModel trackListViewModel,
        IServiceScopeFactory serviceScopeFactory)
    {
        _messageBus = messageBus;
        _scanService = scanService;
        _serviceScopeFactory = serviceScopeFactory;
        _trackListViewModel = trackListViewModel;
        ScanViewModel = scanViewModel;

        _messageBus.Subscribe<RetroLibraryLoadedEvent>(_ => ReloadCollectionsAsync().ConfigureAwait(false))
            .BindToApplicationLifetime();

        ShowScannerCommand = ReactiveCommand.Create(() => { ShowScanner = true; });
        BackCommand = ReactiveCommand.Create(() => { ShowScanner = false; });
    }

    public RetroScanViewModel ScanViewModel { get; }
    public ObservableCollection<RetroCollectionViewModel> Collections { get; } = [];

    public override IPluginDetailsViewModel? DetailsViewModel => _trackListViewModel;

    public bool ShowScanner
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool HasCollections => Collections.Count > 0;
    public int CollectionCount => Collections.Count;

    public ReactiveCommand<Unit, Unit> ShowScannerCommand { get; }
    public ReactiveCommand<Unit, Unit> BackCommand { get; }

    public override IconDescriptor Icon => MaterialIconKind.Chip;
    public override string FriendlyName => "Retro Modules";
    public override string PluginName => "Retro";

    public override void PerformSearch(string searchTerms)
    {
    }

    protected override void ScanForMedia()
    {
        _messageBus.Publish(new MediaLibraryScanItemsEvent(MediaLibraryIds.RetroMediaLibraryId));
    }

    protected override async Task InitialiseAsync()
    {
        await ReloadCollectionsAsync();
    }

    private void OpenCollection(RetroCollectionViewModel vm)
    {
        var collection = vm.Collection;
        var trackCollection = new RetroTrackCollection
        {
            CollectionId = collection.Id,
            Name = collection.CustomName ?? collection.Name,
            OrderedTracks = collection.Tracks.Cast<ITrack>().ToList(),
            SourceCollection = collection
        };
        _messageBus.Publish(new MediaBrowserTrackCollectionChangedEvent(trackCollection));
        _messageBus.Publish(new MediaBrowserViewChangedEvent(MediaBrowserViewType.Tracks));
    }

    private async Task ReloadCollectionsAsync()
    {
        try
        {
            using var scope = _serviceScopeFactory.CreateScope();
            var mediaPoolRepository = scope.ServiceProvider.GetRequiredService<IMediaPoolRepository>();
            var pools = (await mediaPoolRepository.GetAllAsync()).ToDictionary(p => p.Id);
            var collections = await _scanService.LoadAllCollectionsAsync(pools);

            Dispatcher.UIThread.Post(() =>
            {
                Collections.Clear();

                foreach (var col in collections)
                {
                    var vm = new RetroCollectionViewModel(col);
                    vm.SelectCommand.Subscribe(_ => OpenCollection(vm));
                    Collections.Add(vm);
                }

                this.RaisePropertyChanged(nameof(CollectionCount));
                this.RaisePropertyChanged(nameof(HasCollections));
            });
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() =>
                OperationInfo = $"Failed to load library: {ex.Message}");
        }
    }
}
