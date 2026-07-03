// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.UI;
using System.Reactive;
using Album.Plugin.Events;
using Album.Plugin.Metadata;
using Aurena.Core.MessageBus;
using Aurena.UI.Editors;
using ReactiveUI;

namespace Album.Plugin.MediaScan;

internal class MediaScanSettingsViewModel : ViewModelBase, ISettingsSection
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly AcoustIdSettings _settings;

    public MediaScanSettingsViewModel(IMemoryMessageBus messageBus, AcoustIdSettings settings)
    {
        _messageBus = messageBus;
        _settings = settings;

        ApiKey = settings.ApiKey;
        MinimumConfidence = settings.MinimumConfidence;

        ApplyCommand = ReactiveCommand.Create(Apply);
    }

    public string ApiKey
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public double MinimumConfidence
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ReactiveCommand<Unit, Unit> ApplyCommand { get; }

    // State is fully established from the injected settings in the constructor, so there is nothing to
    // refresh when the Settings editor opens.
    public void Initialise()
    {
    }

    private void Apply()
    {
        _settings.ApiKey = ApiKey;
        _settings.MinimumConfidence = MinimumConfidence;

        _messageBus.Publish(new MediaScanSettingsChangedEvent(ApiKey, MinimumConfidence));
    }
}