// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Reactive;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.UI;
using Aurena.UI.Editors;
using Aurena.UI.Icons;
using Aurena.UI.Threading;
using Avalonia.Threading;
using Material.Icons;
using ReactiveUI;

namespace Podcast.Plugin.Settings;

internal class PodcastSettingsEditorViewModel : EditorViewModel
{
    private readonly IDispatcher _dispatcher;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly PodcastSettings _settings;

    public PodcastSettingsEditorViewModel(
        IMemoryMessageBus messageBus,
        IMediaPoolService mediaPoolService,
        IDispatcher dispatcher,
        PodcastSettings settings)
    {
        _messageBus = messageBus;
        _mediaPoolService = mediaPoolService;
        _dispatcher = dispatcher;
        _settings = settings;

        ApiKey = settings.ApiKey;
        ApiSecret = settings.ApiSecret;
        RefreshIntervalMinutes = settings.RefreshIntervalMinutes;
        AutoDownload = settings.AutoDownload;

        ApplyCommand = ReactiveCommand.Create(Apply);

        _messageBus.SubscribeAsync<MediaPoolsChangedEvent>(_ => LoadPoolsAsync())
            .BindToApplicationLifetime();

        _ = LoadPoolsAsync();
    }

    public override IconDescriptor Icon => MaterialIconKind.Podcast;
    public override string FriendlyName => "Podcasts";
    public override string EditorName => "Podcasts";

    public string ApiKey
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string ApiSecret
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public int RefreshIntervalMinutes
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ObservableCollection<MediaPoolItem> AvailablePools { get; } = [];

    public MediaPoolItem? SelectedPool
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool AutoDownload
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ReactiveCommand<Unit, Unit> ApplyCommand { get; }

    private async Task LoadPoolsAsync()
    {
        var pools = await _mediaPoolService.GetAllAsync();

        // Preserve the in-flight selection across a live reload; fall back to the saved default.
        var currentId = SelectedPool?.Id ?? _settings.DefaultPoolId;

        await _dispatcher.InvokeAsync(() =>
        {
            AvailablePools.Clear();
            foreach (var pool in pools)
            {
                AvailablePools.Add(new MediaPoolItem
                {
                    Id = pool.Id,
                    Name = pool.Name,
                    RootPath = pool.RootPath,
                    IsDefault = pool.IsDefault
                });
            }

            SelectedPool = currentId is { } id
                ? AvailablePools.FirstOrDefault(p => p.Id == id)
                : null;
        });
    }

    private void Apply()
    {
        _settings.ApiKey = ApiKey;
        _settings.ApiSecret = ApiSecret;
        _settings.RefreshIntervalMinutes = RefreshIntervalMinutes;
        _settings.DefaultMediaPoolId = SelectedPool?.Id.ToString() ?? string.Empty;
        _settings.AutoDownload = AutoDownload;

        _messageBus.Publish(new PodcastSettingsChangedEvent(
            ApiKey, ApiSecret, RefreshIntervalMinutes, _settings.DefaultMediaPoolId, AutoDownload));
    }
}