// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.ObjectModel;
using System.Reactive;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.UI;
using Aurena.UI.Editors;
using Aurena.UI.Extensions;
using Aurena.UI.Icons;
using Avalonia.Threading;
using IconPacks.Avalonia.PhosphorIcons;
using ReactiveUI;

namespace Podcast.Plugin.Settings;

// The Podcast editor auto-saves: every settings-bearing setter persists on change (text boxes commit on
// focus-loss), with no Apply button. Persistence is suppressed while state is being established from outside
// the user — the constructor seed and the async pool reload (which selects the saved default) — so those do
// not masquerade as edits.
internal class PodcastSettingsEditorViewModel : EditorViewModel
{
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly PodcastSettings _settings;
    private bool _isApiKeyVisible;
    private bool _isApiSecretVisible;
    private bool _suppressPersist = true;

    public PodcastSettingsEditorViewModel(
        IMemoryMessageBus messageBus,
        IMediaPoolService mediaPoolService,
        IDispatcher dispatcher,
        PodcastSettings settings)
        : base(dispatcher)
    {
        _messageBus = messageBus;
        _mediaPoolService = mediaPoolService;
        _settings = settings;

        ApiKey = settings.ApiKey;
        ApiSecret = settings.ApiSecret;
        RefreshIntervalMinutes = settings.RefreshIntervalMinutes;
        AutoDownload = settings.AutoDownload;

        ToggleApiKeyVisibilityCommand = ReactiveCommand.Create(() => IsApiKeyVisible = !IsApiKeyVisible);
        ToggleApiSecretVisibilityCommand = ReactiveCommand.Create(() => IsApiSecretVisible = !IsApiSecretVisible);

        _messageBus.SubscribeAsync<MediaPoolsChangedEvent>(_ => LoadPoolsAsync());

        // Seeding done; the initial pool load re-suppresses around its own programmatic selection.
        _suppressPersist = false;
        _ = LoadPoolsAsync();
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

        // Preserve the in-flight selection across a live reload; fall back to the saved default.
        var currentId = SelectedPool?.Id ?? _settings.DefaultPoolId;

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
            SelectedPool = currentId is { } id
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
        _settings.DefaultMediaPoolId = SelectedPool?.Id.ToString() ?? string.Empty;
        _settings.AutoDownload = AutoDownload;

        _messageBus.Publish(new PodcastSettingsChangedEvent(
            ApiKey, ApiSecret, RefreshIntervalMinutes, _settings.DefaultMediaPoolId, AutoDownload));
    }
}