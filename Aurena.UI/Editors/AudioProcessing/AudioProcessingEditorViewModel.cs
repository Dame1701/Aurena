// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Linq;
using System.Reactive;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using System.Windows.Input;
using Aurena.Core.Configuration;
using Aurena.Core.Equalizer;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.UI.Common;
using Aurena.UI.Icons;
using Avalonia.Threading;
using Material.Icons;
using ReactiveUI;

namespace Aurena.UI.Editors;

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

    // Slider drags fire a flood of band changes; the live audio update is immediate (per-band event)
    // but the settings file write is debounced so we don't rewrite appsettings.json on every tick.
    private static readonly TimeSpan GainPersistDelay = TimeSpan.FromMilliseconds(500);

    private readonly IDispatcher _dispatcher;
    private readonly EqualizerSettings _equalizerSettings;
    private readonly Subject<Unit> _gainChanged = new();
    private readonly IDisposable _gainPersistSubscription;
    private readonly IDisposable _gainsAppliedSubscription;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IEqualizerPresetCatalog _presetCatalog;
    private readonly VuMeterSettings _vuMeterSettings;
    private GenreBlendStrategy _autoStrategy;
    private int _crossfadeDurationSeconds;
    private bool _crossfadeEnabled;
    private string _matchedGenresLabel = string.Empty;
    private EqualizerMode _mode;
    private bool _pinkNoiseCorrection;
    private string? _selectedPresetName;
    private bool _showVuMeter;
    // True while we set SelectedPresetName ourselves (clearing it on a manual drag), so the setter
    // doesn't treat it as the user choosing a preset and re-apply a curve.
    private bool _suppressPresetApply;

    // Parameterless constructor for the Avalonia designer
    public AudioProcessingEditorViewModel() : this(new NullMessageBus(), new CrossfadeSettings(), new VuMeterSettings(),
        new EqualizerSettings(), new JsonEqualizerPresetCatalog(), null, Dispatcher.UIThread)
    {
    }

    public AudioProcessingEditorViewModel(
        IMemoryMessageBus messageBus,
        CrossfadeSettings crossfadeSettings,
        VuMeterSettings vuMeterSettings,
        EqualizerSettings equalizerSettings,
        IEqualizerPresetCatalog presetCatalog,
        VuMeterViewModel? vuMeterViewModel,
        IDispatcher dispatcher)
    {
        _messageBus = messageBus;
        _vuMeterSettings = vuMeterSettings;
        _equalizerSettings = equalizerSettings;
        _presetCatalog = presetCatalog;
        _dispatcher = dispatcher;
        _crossfadeEnabled = crossfadeSettings.Enabled;
        _crossfadeDurationSeconds = crossfadeSettings.DurationSeconds;
        _pinkNoiseCorrection = vuMeterSettings.PinkNoiseCorrection;
        _showVuMeter = vuMeterSettings.ShowEqVuMeter;
        _selectedPresetName = equalizerSettings.SelectedPresetName;
        _mode = equalizerSettings.Mode;
        _autoStrategy = equalizerSettings.AutoStrategy;

        VuMeter = vuMeterViewModel ?? new VuMeterViewModel(messageBus, dispatcher, new VuMeterSettings());

        PresetNames = presetCatalog.Presets.Select(p => p.Name).ToArray();

        Bands = BandDefinitions
            .Select((band, i) => new EqualizerBand(i, band.Label, band.Description, OnBandGainChanged,
                GainAt(equalizerSettings.ManualGains, i)))
            .ToArray();

        _gainPersistSubscription = _gainChanged
            .Throttle(GainPersistDelay)
            .Subscribe(_ => PersistEqualizerSettings());

        // The sliders mirror whatever curve gets applied — a preset pick here, or auto-mode elsewhere.
        _gainsAppliedSubscription = _messageBus.Subscribe<EqualizerGainsChangedEvent>(OnGainsApplied);

        ResetCommand = ReactiveCommand.Create(ResetAllBands);
        SetModeCommand = ReactiveCommand.Create<EqualizerMode>(m => Mode = m);
        DecrementDurationCommand = ReactiveCommand.Create(() => CrossfadeDurationSeconds--);
        IncrementDurationCommand = ReactiveCommand.Create(() => CrossfadeDurationSeconds++);
    }

    public string[] PresetNames { get; }

    /// <summary>The preset chosen in the dropdown; null means a custom (hand-tweaked) curve.</summary>
    public string? SelectedPresetName
    {
        get => _selectedPresetName;
        set
        {
            this.RaiseAndSetIfChanged(ref _selectedPresetName, value);
            if (!_suppressPresetApply && value is not null)
            {
                ApplyPreset(value);
            }
        }
    }

    public EqualizerMode Mode
    {
        get => _mode;
        set
        {
            if (_mode == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref _mode, value);
            this.RaisePropertyChanged(nameof(IsOff));
            this.RaisePropertyChanged(nameof(IsManual));
            this.RaisePropertyChanged(nameof(IsAuto));
            _equalizerSettings.Mode = value;
            ApplyMode();
            PublishEqualizerSettings();
        }
    }

    // Checked-state for the three mode icon buttons.
    public bool IsOff => _mode == EqualizerMode.Off;
    public bool IsManual => _mode == EqualizerMode.Manual;
    public bool IsAuto => _mode == EqualizerMode.Auto;

    public GenreBlendStrategy AutoStrategy
    {
        get => _autoStrategy;
        set
        {
            if (_autoStrategy == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref _autoStrategy, value);
            _equalizerSettings.AutoStrategy = value;
            PublishEqualizerSettings();
        }
    }

    public GenreBlendStrategy[] AutoStrategies { get; } = Enum.GetValues<GenreBlendStrategy>();

    /// <summary>What auto-mode last applied, e.g. "Auto: Rock + Electronic/Dance" — blank unless in Auto.</summary>
    public string MatchedGenresLabel
    {
        get => _matchedGenresLabel;
        private set
        {
            this.RaiseAndSetIfChanged(ref _matchedGenresLabel, value);
            this.RaisePropertyChanged(nameof(ShowMatchedGenresLabel));
        }
    }

    // Drive the readout's visibility off the text, not the mode — an empty-but-visible line still adds
    // the panel's spacing, which made the layout jump when switching modes before a curve was applied.
    public bool ShowMatchedGenresLabel => !string.IsNullOrEmpty(_matchedGenresLabel);

    public ICommand SetModeCommand { get; }

    private static double GainAt(double[] gains, int index)
    {
        return index >= 0 && index < gains.Length ? gains[index] : 0;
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
        // A manual drag drops out of Auto into Manual (the drag itself is the new curve, so don't
        // re-apply a mode curve over it) and means it no longer matches any preset — clear the dropdown
        // selection. Apply to the engine immediately; debounce the settings file write.
        DropToManualOnEdit();
        ClearSelectedPreset();
        _messageBus.Publish(new EqualizerBandChangedEvent(bandIndex, gain));
        _gainChanged.OnNext(Unit.Default);
    }

    private void DropToManualOnEdit()
    {
        if (_mode == EqualizerMode.Manual)
        {
            return;
        }

        this.RaiseAndSetIfChanged(ref _mode, EqualizerMode.Manual, nameof(Mode));
        this.RaisePropertyChanged(nameof(IsOff));
        this.RaisePropertyChanged(nameof(IsManual));
        this.RaisePropertyChanged(nameof(IsAuto));
        _equalizerSettings.Mode = EqualizerMode.Manual;
        MatchedGenresLabel = string.Empty;
    }

    private void ApplyPreset(string name)
    {
        var preset = _presetCatalog.Find(name);
        if (preset is null)
        {
            return;
        }

        // Choosing a preset is a manual choice. Publish the curve (the engine applies it and our own
        // subscription moves the sliders), then persist the new state.
        _equalizerSettings.Mode = EqualizerMode.Manual;
        _equalizerSettings.SelectedPresetName = name;
        _messageBus.Publish(new EqualizerGainsChangedEvent((double[])preset.Gains.Clone(), name));
        _equalizerSettings.ManualGains = (double[])preset.Gains.Clone();
        PublishEqualizerSettings();
    }

    // Off bypasses the EQ (flat); Manual restores the saved curve; Auto hands off to the coordinator,
    // which applies a curve on the next track change.
    private void ApplyMode()
    {
        switch (_mode)
        {
            case EqualizerMode.Off:
                MatchedGenresLabel = string.Empty;
                _messageBus.Publish(new EqualizerGainsChangedEvent(new double[EqualizerSettings.BandCount], "Off"));
                break;
            case EqualizerMode.Manual:
                MatchedGenresLabel = string.Empty;
                _messageBus.Publish(new EqualizerGainsChangedEvent(
                    (double[])_equalizerSettings.ManualGains.Clone(), _selectedPresetName));
                break;
            case EqualizerMode.Auto:
                MatchedGenresLabel = string.Empty;
                break;
        }
    }

    private void OnGainsApplied(EqualizerGainsChangedEvent e)
    {
        // May arrive off the UI thread (auto-mode publishes from a track-change handler).
        _dispatcher.Post(() =>
        {
            foreach (var band in Bands)
            {
                band.SetGainSilent(GainAt(e.Gains, band.BandIndex));
            }

            // Auto-mode tags its curves with an "Auto:" label — surface it under the EQ.
            if (_mode == EqualizerMode.Auto && e.SourceLabel is { } label && label.StartsWith("Auto:"))
            {
                MatchedGenresLabel = label;
            }
        });
    }

    private void ClearSelectedPreset()
    {
        if (_selectedPresetName is null)
        {
            return;
        }

        _suppressPresetApply = true;
        SelectedPresetName = null;
        _suppressPresetApply = false;
        _equalizerSettings.SelectedPresetName = null;
    }

    private void PersistEqualizerSettings()
    {
        _equalizerSettings.ManualGains = Bands.Select(b => b.Gain).ToArray();
        PublishEqualizerSettings();
    }

    private void PublishEqualizerSettings()
    {
        _messageBus.Publish(new EqualizerSettingsChangedEvent(
            _equalizerSettings.Mode,
            _equalizerSettings.AutoStrategy,
            _equalizerSettings.SelectedPresetName,
            _equalizerSettings.ManualGains));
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