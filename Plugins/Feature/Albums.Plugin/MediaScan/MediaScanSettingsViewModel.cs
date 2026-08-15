// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Reactive;
using Albums.Plugin.Events;
using Albums.Plugin.Metadata;
using Aurena.Core.MessageBus;
using Aurena.UI;
using Aurena.UI.Editors;
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;
using ReactiveUI;

namespace Albums.Plugin.MediaScan;

// The AcoustID section auto-saves: editing the API key or confidence threshold persists on change (the key
// box commits on focus-loss), with no Save button.
internal class MediaScanSettingsViewModel : ViewModelBase, ISettingsSection
{
    private readonly bool _loaded;
    private readonly IMemoryMessageBus _messageBus;
    private readonly AcoustIdSettings _settings;
    private bool _isApiKeyVisible;

    public MediaScanSettingsViewModel(IMemoryMessageBus messageBus, AcoustIdSettings settings)
    {
        _messageBus = messageBus;
        _settings = settings;

        ApiKey = settings.ApiKey;
        MinimumConfidence = settings.MinimumConfidence;

        ToggleApiKeyVisibilityCommand = ReactiveCommand.Create(() => IsApiKeyVisible = !IsApiKeyVisible);

        _loaded = true;
    }

    public string ApiKey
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

    public ReactiveCommand<Unit, bool> ToggleApiKeyVisibilityCommand { get; }

    public double MinimumConfidence
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            Persist();
        }
    }

    public SettingsSectionCategory Category => SettingsSectionCategory.Library;

    // State is fully established from the injected settings in the constructor, so there is nothing to
    // refresh when the Settings editor opens.
    public void Initialise()
    {
    }

    private void Persist()
    {
        // Nothing to save while the constructor is still seeding the stored values.
        if (!_loaded)
        {
            return;
        }

        _settings.ApiKey = ApiKey;
        _settings.MinimumConfidence = MinimumConfidence;

        _messageBus.Publish(new MediaScanSettingsChangedEvent(ApiKey, MinimumConfidence));
    }
}