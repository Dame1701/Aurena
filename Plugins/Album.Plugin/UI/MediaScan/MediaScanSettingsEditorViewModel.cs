// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive;
using Album.Plugin.Settings;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.UI.Editors;
using Audora.UI.Icons;
using Material.Icons;
using ReactiveUI;

namespace Album.Plugin.UI.MediaScan;

public class MediaScanSettingsEditorViewModel : EditorViewModel
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly MediaScanSettings _settings;

    public MediaScanSettingsEditorViewModel(IMemoryMessageBus messageBus, MediaScanSettings settings)
    {
        _messageBus = messageBus;
        _settings = settings;

        AcoustIdApiKey = settings.AcoustIdApiKey;
        MinimumConfidence = settings.MinimumConfidence;
        ScanParallelism = settings.ScanParallelism;
        UseMusicBrainz = settings.UseMusicBrainz;

        DecrementParallelismCommand = ReactiveCommand.Create(
            () => { ScanParallelism--; },
            this.WhenAnyValue(x => x.ScanParallelism, p => p > 1));

        IncrementParallelismCommand = ReactiveCommand.Create(
            () => { ScanParallelism++; },
            this.WhenAnyValue(x => x.ScanParallelism, p => p < 16));

        ApplyCommand = ReactiveCommand.Create(Apply);
    }

    public override IconDescriptor Icon => MaterialIconKind.FolderMusic;
    public override string FriendlyName => "Media Manager";
    public override string EditorName => "MediaManager";

    public string AcoustIdApiKey
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public double MinimumConfidence
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int ScanParallelism
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool UseMusicBrainz
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ReactiveCommand<Unit, Unit> ApplyCommand { get; }
    public ReactiveCommand<Unit, Unit> DecrementParallelismCommand { get; }
    public ReactiveCommand<Unit, Unit> IncrementParallelismCommand { get; }

    private void Apply()
    {
        _settings.AcoustIdApiKey = AcoustIdApiKey;
        _settings.MinimumConfidence = MinimumConfidence;
        _settings.ScanParallelism = ScanParallelism;
        _settings.UseMusicBrainz = UseMusicBrainz;

        _messageBus.Publish(new MediaScanSettingsChangedEvent(
            AcoustIdApiKey,
            MinimumConfidence,
            ScanParallelism,
            UseMusicBrainz));
    }
}