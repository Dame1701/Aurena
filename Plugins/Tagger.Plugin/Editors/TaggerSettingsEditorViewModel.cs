// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.UI.Editors;
using Audora.UI.Icons;
using Material.Icons;
using ReactiveUI;
using Tagger.Plugin.Settings;

namespace Tagger.Plugin.Editors;

public class TaggerSettingsEditorViewModel : EditorViewModel
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly TaggerSettings _settings;

    public TaggerSettingsEditorViewModel(IMemoryMessageBus messageBus, TaggerSettings settings)
    {
        _messageBus = messageBus;
        _settings = settings;

        AcoustIdApiKey = settings.AcoustIdApiKey;
        MinimumConfidence = settings.MinimumConfidence;
        ScanParallelism = settings.ScanParallelism;
        OverwriteTitle = settings.OverwriteTitle;
        OverwriteArtist = settings.OverwriteArtist;
        OverwriteAlbum = settings.OverwriteAlbum;
        OverwriteYear = settings.OverwriteYear;
        OverwriteTrackNumber = settings.OverwriteTrackNumber;

        DecrementParallelismCommand = ReactiveCommand.Create(
            () => { ScanParallelism--; },
            this.WhenAnyValue(x => x.ScanParallelism, p => p > 1));

        IncrementParallelismCommand = ReactiveCommand.Create(
            () => { ScanParallelism++; },
            this.WhenAnyValue(x => x.ScanParallelism, p => p < 16));

        ApplyCommand = ReactiveCommand.Create(Apply,
            this.WhenAnyValue(x => x.AcoustIdApiKey, key => !string.IsNullOrWhiteSpace(key)));
    }

    public override IconDescriptor Icon => MaterialIconKind.Fingerprint;
    public override string FriendlyName => "Tagger";
    public override string EditorName => "Tagger";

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

    public bool OverwriteTitle
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool OverwriteArtist
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool OverwriteAlbum
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool OverwriteYear
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool OverwriteTrackNumber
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
        _settings.OverwriteTitle = OverwriteTitle;
        _settings.OverwriteArtist = OverwriteArtist;
        _settings.OverwriteAlbum = OverwriteAlbum;
        _settings.OverwriteYear = OverwriteYear;
        _settings.OverwriteTrackNumber = OverwriteTrackNumber;

        _messageBus.Publish(new TaggerSettingsChangedEvent(
            AcoustIdApiKey,
            MinimumConfidence,
            ScanParallelism,
            OverwriteTitle,
            OverwriteArtist,
            OverwriteAlbum,
            OverwriteYear,
            OverwriteTrackNumber));
    }
}
