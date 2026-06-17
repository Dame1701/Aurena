// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive;
using Album.Plugin.Events;
using Album.Plugin.Metadata;
using Aurena.Core.MessageBus;
using Aurena.UI.Editors;
using Aurena.UI.Icons;
using ReactiveUI;
using IconPacks.Avalonia.PhosphorIcons;

namespace Album.Plugin.MediaScan;

internal class MediaScanSettingsEditorViewModel : EditorViewModel
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly AcoustIdSettings _settings;

    public MediaScanSettingsEditorViewModel(IMemoryMessageBus messageBus, AcoustIdSettings settings)
    {
        _messageBus = messageBus;
        _settings = settings;

        ApiKey = settings.ApiKey;
        MinimumConfidence = settings.MinimumConfidence;

        ApplyCommand = ReactiveCommand.Create(Apply);
    }

    public override IconDescriptor Icon => PackIconPhosphorIconsKind.Folder;
    public override string FriendlyName => "Media Management";
    public override string EditorName => "MediaManager";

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

    private void Apply()
    {
        _settings.ApiKey = ApiKey;
        _settings.MinimumConfidence = MinimumConfidence;

        _messageBus.Publish(new MediaScanSettingsChangedEvent(ApiKey, MinimumConfidence));
    }
}