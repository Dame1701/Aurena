// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Reactive;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;
using Aurena.Core.MessageBus;
using Aurena.UI;
using Aurena.UI.Icons;
using Aurena.UI.Threading;
using Avalonia.Threading;
using Material.Icons;
using ReactiveUI;
using RetroFormats.Plugin.Events;
using RetroFormats.Plugin.Scan;
using RetroFormats.Plugin.Settings;

namespace RetroFormats.Plugin.Library;

internal sealed class RetroLibraryPluginViewModel : MediaPluginViewModel
{
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly RetroScanService _scanService;
    private readonly RetroFormatsSettings _settings;
    private readonly RetroTrackListViewModel _trackListViewModel;
    private readonly IDispatcher _dispatcher;

    public RetroLibraryPluginViewModel(
        IMemoryMessageBus messageBus,
        RetroScanService scanService,
        RetroScanViewModel scanViewModel,
        RetroTrackListViewModel trackListViewModel,
        IMediaPoolService mediaPoolService,
        RetroFormatsSettings settings,
        IDispatcher dispatcher)
    {
        _messageBus = messageBus;
        _scanService = scanService;
        _mediaPoolService = mediaPoolService;
        _settings = settings;
        _trackListViewModel = trackListViewModel;
        _dispatcher = dispatcher;
        ScanViewModel = scanViewModel;

        _messageBus.Subscribe<RetroLibraryLoadedEvent>(_ => ReloadCollectionsAsync().ConfigureAwait(false))
            .BindToApplicationLifetime();

        _messageBus.Subscribe<RetroSettingsChangedEvent>(OnSettingsChanged)
            .BindToApplicationLifetime();

        ShowScannerCommand = ReactiveCommand.Create(() => { ShowScanner = true; });
        BackCommand = ReactiveCommand.Create(() => { ShowScanner = false; });
    }

    public RetroScanViewModel ScanViewModel { get; }
    public ObservableCollection<RetroCollectionViewModel> Collections { get; } = [];

    public override IPluginDetailsViewModel DetailsViewModel => _trackListViewModel;

    public bool ShowScanner
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool HasCollections => Collections.Count > 0;
    public int CollectionCount => Collections.Count;

    public string CollectionCountLabel => $"{CollectionCount} collection{(CollectionCount == 1 ? string.Empty : "s")}";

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
            CollectionId = (Guid)collection.Id,
            Name = collection.CustomName ?? collection.Name,
            OrderedTracks = collection.Tracks.Cast<ITrack>().ToList(),
            SourceCollection = collection
        };
        _messageBus.Publish(new OpenCollectionEvent(trackCollection));
    }

    private void OnSettingsChanged(RetroSettingsChangedEvent e)
    {
        _settings.MinSubsongDurationSeconds = e.MinSubsongDurationSeconds;
        _ = ReloadCollectionsAsync();
    }

    private async Task ReloadCollectionsAsync()
    {
        try
        {
            var pools = (await _mediaPoolService.GetAllAsync()).ToDictionary(p => p.Id);
            var collections = await _scanService.LoadAllCollectionsAsync(pools, _settings.MinSubsongDurationSeconds);

            _dispatcher.Post(() =>
            {
                Collections.Clear();

                foreach (var col in collections)
                {
                    var vm = new RetroCollectionViewModel(col);
                    vm.SelectCommand.Subscribe(_ => OpenCollection(vm));
                    Collections.Add(vm);
                }

                this.RaisePropertyChanged(nameof(CollectionCount));
                this.RaisePropertyChanged(nameof(CollectionCountLabel));
                this.RaisePropertyChanged(nameof(HasCollections));
            });
        }
        catch (Exception ex)
        {
            _dispatcher.Post(() =>
                OperationInfo = $"Failed to load library: {ex.Message}");
        }
    }
}