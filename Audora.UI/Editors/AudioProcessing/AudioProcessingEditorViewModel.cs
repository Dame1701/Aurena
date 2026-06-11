// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Disposables;
using System.Windows.Input;
using Audora.Core.Configuration;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.UI.Common;
using Audora.UI.Icons;
using Avalonia.Threading;
using Material.Icons;
using ReactiveUI;

namespace Audora.UI.Editors;

public class AudioProcessingEditorViewModel : EditorViewModel
{
    // Standard ISO octave band labels. GStreamer's equalizer-10bands uses fixed centre
    // frequencies (29, 59, 119, 237, 474, 947, 1889, 3770, 7523, 15011 Hz) which are
    // close approximations of these standard bands — band indices map 1-to-1.
    private static readonly (string Label, string Description)[] BandDefinitions =
    [
        ("31 Hz", "Sub-bass — rumble, deep bass"),
        ("62 Hz", "Bass thump — kick drum, deep synth"),
        ("125 Hz", "Bass warmth"),
        ("250 Hz", "Low mids — body of instruments"),
        ("500 Hz", "Midrange"),
        ("1 kHz", "Core vocal / instrument presence"),
        ("2 kHz", "Clarity, attack"),
        ("4 kHz", "Presence, definition"),
        ("8 kHz", "Treble brightness"),
        ("16 kHz", "Air / sparkle")
    ];

    private readonly IMemoryMessageBus _messageBus;
    private readonly VuMeterSettings _vuMeterSettings;
    private int _crossfadeDurationSeconds;
    private bool _crossfadeEnabled;
    private bool _pinkNoiseCorrection;
    private bool _showVuMeter;

    // Parameterless constructor for the Avalonia designer
    public AudioProcessingEditorViewModel() : this(new NullMessageBus(), new CrossfadeSettings(), new VuMeterSettings(),
        null, Dispatcher.UIThread)
    {
    }

    public AudioProcessingEditorViewModel(
        IMemoryMessageBus messageBus,
        CrossfadeSettings crossfadeSettings,
        VuMeterSettings vuMeterSettings,
        VuMeterViewModel? vuMeterViewModel,
        IDispatcher dispatcher)
    {
        _messageBus = messageBus;
        _vuMeterSettings = vuMeterSettings;
        _crossfadeEnabled = crossfadeSettings.Enabled;
        _crossfadeDurationSeconds = crossfadeSettings.DurationSeconds;
        _pinkNoiseCorrection = vuMeterSettings.PinkNoiseCorrection;
        _showVuMeter = vuMeterSettings.ShowEqVuMeter;

        VuMeter = vuMeterViewModel ?? new VuMeterViewModel(messageBus, dispatcher, new VuMeterSettings());

        Bands = BandDefinitions
            .Select((band, i) => new EqualizerBand(i, band.Label, band.Description, OnBandGainChanged))
            .ToArray();

        ResetCommand = ReactiveCommand.Create(ResetAllBands);
        DecrementDurationCommand = ReactiveCommand.Create(() => CrossfadeDurationSeconds--);
        IncrementDurationCommand = ReactiveCommand.Create(() => CrossfadeDurationSeconds++);
    }

    public VuMeterViewModel VuMeter { get; }

    public override IconDescriptor Icon => MaterialIconKind.EqualiserVertical;
    public override string FriendlyName => "Audio Processing";
    public override string EditorName => "AudioProcessing";
    public override double MinWidth => 610;

    public EqualizerBand[] Bands { get; }

    public ICommand ResetCommand { get; }
    public ICommand DecrementDurationCommand { get; }
    public ICommand IncrementDurationCommand { get; }

    public bool PinkNoiseCorrection
    {
        get => _pinkNoiseCorrection;
        set
        {
            this.RaiseAndSetIfChanged(ref _pinkNoiseCorrection, value);
            _vuMeterSettings.PinkNoiseCorrection = value;
            _messageBus.Publish(new VuMeterSettingsChangedEvent(value, _showVuMeter));
        }
    }

    public bool ShowVuMeter
    {
        get => _showVuMeter;
        set
        {
            this.RaiseAndSetIfChanged(ref _showVuMeter, value);
            _vuMeterSettings.ShowEqVuMeter = value;
            _messageBus.Publish(new VuMeterSettingsChangedEvent(_vuMeterSettings.PinkNoiseCorrection, value));
        }
    }

    public bool CrossfadeEnabled
    {
        get => _crossfadeEnabled;
        set
        {
            this.RaiseAndSetIfChanged(ref _crossfadeEnabled, value);
            PublishCrossfadeSettings();
        }
    }

    public int CrossfadeDurationSeconds
    {
        get => _crossfadeDurationSeconds;
        set
        {
            var clamped = Math.Clamp(value, 1, 30);
            this.RaiseAndSetIfChanged(ref _crossfadeDurationSeconds, clamped);
            PublishCrossfadeSettings();
        }
    }

    private void OnBandGainChanged(int bandIndex, double gain)
    {
        _messageBus.Publish(new EqualizerBandChangedEvent(bandIndex, gain));
    }

    private void PublishCrossfadeSettings()
    {
        _messageBus.Publish(new CrossfadeSettingsChangedEvent(_crossfadeEnabled, _crossfadeDurationSeconds));
    }

    private void ResetAllBands()
    {
        foreach (var band in Bands)
        {
            band.Gain = 0;
        }
    }

    private sealed class NullMessageBus : IMemoryMessageBus
    {
        public IDisposable Subscribe<T>(Action<T> handler)
        {
            return Disposable.Empty;
        }

        public IDisposable SubscribeAsync<T>(Func<T, Task> handler)
        {
            return Disposable.Empty;
        }

        public void Publish<T>(T domainEvent) where T : class
        {
        }

        public void PublishSync<T>(T domainEvent) where T : class
        {
        }
    }
}