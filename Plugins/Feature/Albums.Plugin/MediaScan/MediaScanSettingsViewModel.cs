// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive;
using System.Reactive.Concurrency;
using System.Reactive.Linq;
using Albums.Plugin.Events;
using Albums.Plugin.Metadata;
using Aurena.Core.MessageBus;
using Aurena.UI;
using Aurena.UI.Editors;
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;
using ReactiveUI;

namespace Albums.Plugin.MediaScan;

// The AcoustID section auto-saves: editing the API key or confidence threshold persists once the edit has
// settled (the key box commits on focus-loss, and a dragged slider is one edit, not one per tick), with no
// Save button.
internal class MediaScanSettingsViewModel : ViewModelBase, ISettingsSection
{
    internal static readonly TimeSpan SettleDelay = TimeSpan.FromMilliseconds(400);

    private readonly IMemoryMessageBus _messageBus;
    private readonly AcoustIdSettings _settings;
    private bool _isApiKeyVisible;

    public MediaScanSettingsViewModel(IMemoryMessageBus messageBus, AcoustIdSettings settings, IScheduler? scheduler = null)
    {
        _messageBus = messageBus;
        _settings = settings;

        ApiKey = settings.ApiKey;
        MinimumConfidence = settings.MinimumConfidence;

        ToggleApiKeyVisibilityCommand = ReactiveCommand.Create(() => IsApiKeyVisible = !IsApiKeyVisible);

        // Subscribed after the stored values are seeded, so construction itself persists nothing.
        Disposables.Add(this.WhenAnyValue(x => x.ApiKey, x => x.MinimumConfidence)
            .Skip(1)
            .Throttle(SettleDelay, scheduler ?? TaskPoolScheduler.Default)
            .Subscribe(_ => Persist()));
    }

    public string ApiKey
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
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
        _settings.ApiKey = ApiKey;
        _settings.MinimumConfidence = MinimumConfidence;

        _messageBus.Publish(new AcoustIdSettingsChangedEvent(ApiKey, MinimumConfidence));
    }
}