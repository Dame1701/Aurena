// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.ObjectModel;
using System.Reactive;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.UI;
using Aurena.UI.Common;
using Aurena.UI.Editors;
using Aurena.UI.Extensions;
using Aurena.UI.Icons;
using Avalonia.Threading;
using IconPacks.Avalonia.PhosphorIcons;
using Microsoft.Extensions.Logging;
using Podcast.Plugin.Shared;
using ReactiveUI;

namespace Podcast.Plugin.Settings;

// The Podcast editor auto-saves: every settings-bearing setter persists on change (text boxes commit on
// focus-loss), with no Apply button. Persistence is suppressed while state is being established from outside
// the user — the constructor seed and the async pool reload (which selects the saved default) — so those do
// not masquerade as edits.
internal class PodcastSettingsEditorViewModel : EditorViewModel
{
    private readonly IMediaPoolService _mediaPoolService;
    private readonly ILogger<PodcastSettingsEditorViewModel> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly PodcastSettings _settings;
    private bool _isApiKeyVisible;
    private bool _isApiSecretVisible;
    private bool _poolChosenByUser;
    private bool _suppressPersist = true;

    public PodcastSettingsEditorViewModel(
        IMemoryMessageBus messageBus,
        IMediaPoolService mediaPoolService,
        IDispatcher dispatcher,
        PodcastSettings settings,
        ILogger<PodcastSettingsEditorViewModel> logger)
        : base(dispatcher)
    {
        _messageBus = messageBus;
        _mediaPoolService = mediaPoolService;
        _settings = settings;
        _logger = logger;

        ApiKey = settings.ApiKey;
        ApiSecret = settings.ApiSecret;
        RefreshIntervalMinutes = settings.RefreshIntervalMinutes;
        AutoDownload = settings.AutoDownload;
        _poolChosenByUser = settings.DefaultPoolId is not null;

        ToggleApiKeyVisibilityCommand = ReactiveCommand.Create(() => IsApiKeyVisible = !IsApiKeyVisible);
        ToggleApiSecretVisibilityCommand = ReactiveCommand.Create(() => IsApiSecretVisible = !IsApiSecretVisible);

        _messageBus.SubscribeAsync<MediaPoolsChangedEvent>(_ => LoadPoolsAsync());

        // Seeding done; the initial pool load re-suppresses around its own programmatic selection. Nothing
        // awaits this first load — the bus awaits every one after it — so a failure would otherwise leave an
        // empty pool list with no record of why.
        _suppressPersist = false;
        FireAndForget.Run(LoadPoolsAsync, _logger);
    }

    public override IconDescriptor Icon => PackIconPhosphorIconsKind.MicrophoneStage;
    public override string FriendlyName => "Podcasts";
    public override string EditorName => "Podcasts";
    public override bool IsTabEditor => true;

    public string ApiKey
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            Persist();
        }
    } = string.Empty;

    public string ApiSecret
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            Persist();
        }
    } = string.Empty;

    public bool IsApiKeyVisible
    {
        get => _isApiKeyVisible;
        private set
        {
            this.RaiseAndSetIfChanged(ref _isApiKeyVisible, value);
            this.RaisePropertyChanged(nameof(ApiKeyChar));
            this.RaisePropertyChanged(nameof(ApiKeyVisibilityIconKind));
        }
    }

    public char ApiKeyChar => _isApiKeyVisible ? '\0' : '•';

    public IconDescriptor ApiKeyVisibilityIconKind =>
        _isApiKeyVisible ? PackIconPhosphorIconsKind.EyeSlash : PackIconPhosphorIconsKind.Eye;

    public bool IsApiSecretVisible
    {
        get => _isApiSecretVisible;
        private set
        {
            this.RaiseAndSetIfChanged(ref _isApiSecretVisible, value);
            this.RaisePropertyChanged(nameof(ApiSecretChar));
            this.RaisePropertyChanged(nameof(ApiSecretVisibilityIconKind));
        }
    }

    public char ApiSecretChar => _isApiSecretVisible ? '\0' : '•';

    public IconDescriptor ApiSecretVisibilityIconKind =>
        _isApiSecretVisible ? PackIconPhosphorIconsKind.EyeSlash : PackIconPhosphorIconsKind.Eye;

    public ReactiveCommand<Unit, bool> ToggleApiKeyVisibilityCommand { get; }

    public ReactiveCommand<Unit, bool> ToggleApiSecretVisibilityCommand { get; }

    public int RefreshIntervalMinutes
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            Persist();
        }
    }

    public ObservableCollection<MediaPoolItem> AvailablePools { get; } = [];

    public MediaPoolItem? SelectedPool
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);

            // Only the user picking a pool pins it; an auto-selection keeps tracking the app default pool.
            if (!_suppressPersist)
            {
                _poolChosenByUser = true;
            }

            Persist();
        }
    }

    public bool AutoDownload
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            Persist();
        }
    }

    private async Task LoadPoolsAsync()
    {
        var pools = await _mediaPoolService.GetAllAsync();

        // A pool the user picked — saved, or chosen since the editor opened — survives a live reload;
        // otherwise the selection follows whichever pool is marked default, matching where a new
        // subscription would actually download to.
        var chosenId = _poolChosenByUser ? SelectedPool?.Id ?? _settings.DefaultPoolId : null;
        var resolvedId = PodcastPoolSelection.Resolve(pools, chosenId)?.Id;

        await RunOnUi(() =>
        {
            AvailablePools.ReplaceWith(pools.Select(pool => new MediaPoolItem
            {
                Id = pool.Id,
                Name = pool.Name,
                RootPath = pool.RootPath,
                IsDefault = pool.IsDefault
            }));

            // Restoring the selection is not a user edit, so don't persist it.
            _suppressPersist = true;
            SelectedPool = resolvedId is { } id
                ? AvailablePools.FirstOrDefault(p => p.Id == id)
                : null;
            _suppressPersist = false;
        });
    }

    private void Persist()
    {
        if (_suppressPersist)
        {
            return;
        }

        _settings.ApiKey = ApiKey;
        _settings.ApiSecret = ApiSecret;
        _settings.RefreshIntervalMinutes = RefreshIntervalMinutes;
        _settings.DefaultMediaPoolId = _poolChosenByUser && SelectedPool is { } pool
            ? pool.Id.ToString()
            : string.Empty;
        _settings.AutoDownload = AutoDownload;

        _messageBus.Publish(new PodcastSettingsChangedEvent(
            ApiKey, ApiSecret, RefreshIntervalMinutes, _settings.DefaultMediaPoolId, AutoDownload));
    }
}