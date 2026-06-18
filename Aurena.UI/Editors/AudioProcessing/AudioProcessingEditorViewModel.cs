// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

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
using ReactiveUI;
using IconPacks.Avalonia.PhosphorIcons;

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
    private bool _bypassed;
    private int _crossfadeDurationSeconds;
    private bool _crossfadeEnabled;
    private EqualizerMode _mode;
    private bool _pinkNoiseCorrection;
    private string? _selectedPresetName;

    private bool _showVuMeter;

    // True while we set SelectedPresetName ourselves (clearing it on a manual drag), so the setter
    // doesn't treat it as the user choosing a preset and re-apply a curve.
    private bool _suppressPresetApply;

    // Parameterless constructor for the Avalonia designer
    public AudioProcessingEditorViewModel() : this(new NullMessageBus(), new CrossfadeSettings(), new VuMeterSettings(),
        new EqualizerSettings(), new JsonEqualizerPresetCatalog(),
        new VuMeterViewModel(new NullMessageBus(), Dispatcher.UIThread, new VuMeterSettings()), Dispatcher.UIThread)
    {
    }

    public AudioProcessingEditorViewModel(
        IMemoryMessageBus messageBus,
        CrossfadeSettings crossfadeSettings,
        VuMeterSettings vuMeterSettings,
        EqualizerSettings equalizerSettings,
        IEqualizerPresetCatalog presetCatalog,
        VuMeterViewModel vuMeterViewModel,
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
        _bypassed = equalizerSettings.Bypassed;
        _autoStrategy = equalizerSettings.AutoStrategy;

        VuMeter = vuMeterViewModel;

        PresetNames = presetCatalog.Presets.Select(p => p.Name).ToArray();

        // Bypassed seeds flat (the saved curve is preserved in settings and restored on un-bypass).
        var seedGains = _bypassed ? Array.Empty<double>() : equalizerSettings.ManualGains;
        Bands = BandDefinitions
            .Select((band, i) => new EqualizerBand(i, band.Label, band.Description, OnBandGainChanged,
                GainAt(seedGains, i)))
            .ToArray();

        _gainPersistSubscription = _gainChanged
            .Throttle(GainPersistDelay)
            .Subscribe(_ => PersistEqualizerSettings());

        // The sliders mirror whatever curve gets applied — a preset pick here, or auto-mode elsewhere.
        _gainsAppliedSubscription = _messageBus.Subscribe<EqualizerGainsChangedEvent>(OnGainsApplied);

        ResetCommand = ReactiveCommand.Create(ResetAllBands);
        SetModeCommand = ReactiveCommand.Create<EqualizerMode>(SetMode);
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
            this.RaisePropertyChanged(nameof(IsManual));
            this.RaisePropertyChanged(nameof(IsAuto));
            _equalizerSettings.Mode = value;
            ApplyMode();
            PublishEqualizerSettings();
        }
    }

    /// <summary>
    ///     Bypass overrides the mode with a flat response. It's an on/off toggle independent of
    ///     Manual/Auto — flipping it off restores whichever mode was engaged before.
    /// </summary>
    public bool IsBypassed
    {
        get => _bypassed;
        set
        {
            if (_bypassed == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref _bypassed, value);
            this.RaisePropertyChanged(nameof(IsManual));
            this.RaisePropertyChanged(nameof(IsAuto));
            this.RaisePropertyChanged(nameof(CanEditEqualizer));
            _equalizerSettings.Bypassed = value;
            ApplyBypass();
            PublishEqualizerSettings();
        }
    }

    // Checked-state for the Manual/Auto radio buttons — both read false while bypassed so the buttons
    // deactivate. The Manual/Auto choice itself is untouched (held in _mode) so it can be restored.
    public bool IsManual => !_bypassed && _mode == EqualizerMode.Manual;
    public bool IsAuto => !_bypassed && _mode == EqualizerMode.Auto;

    // Drives IsEnabled for the mode buttons, the reset button and the bands while bypassed.
    public bool CanEditEqualizer => !_bypassed;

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

    public ICommand SetModeCommand { get; }

    public VuMeterViewModel VuMeter { get; }

    public override IconDescriptor Icon => PackIconPhosphorIconsKind.Equalizer;
    public override string FriendlyName => "Audio Processing";
    public override string EditorName => "AudioProcessing";

    internal EqualizerBand[] Bands { get; }

    public ICommand ResetCommand { get; }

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

    private static double GainAt(double[] gains, int index)
    {
        return index >= 0 && index < gains.Length ? gains[index] : 0;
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
        this.RaisePropertyChanged(nameof(IsManual));
        this.RaisePropertyChanged(nameof(IsAuto));
        _equalizerSettings.Mode = EqualizerMode.Manual;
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

    // A click on the active radio is a no-op on the mode, but the click still visually un-checks the
    // ToggleButton; re-assert the bound state so it snaps back (and stays a "one is always on" pair).
    private void SetMode(EqualizerMode mode)
    {
        Mode = mode;
        this.RaisePropertyChanged(nameof(IsManual));
        this.RaisePropertyChanged(nameof(IsAuto));
    }

    // Toggling bypass on flattens the engine (the sliders follow via OnGainsApplied); toggling it off
    // re-applies whatever mode was engaged. The saved curve/mode in settings are never disturbed.
    private void ApplyBypass()
    {
        if (_bypassed)
        {
            _messageBus.Publish(new EqualizerGainsChangedEvent(new double[EqualizerSettings.BandCount], "Bypass"));
        }
        else
        {
            ApplyMode();
        }
    }

    // Manual restores the saved curve; Auto hands off to the coordinator, which applies a curve on the
    // settings change or next track. While bypassed the engine stays flat, so there's nothing to apply.
    private void ApplyMode()
    {
        if (_bypassed)
        {
            return;
        }

        switch (_mode)
        {
            case EqualizerMode.Manual:
                _messageBus.Publish(new EqualizerGainsChangedEvent(
                    (double[])_equalizerSettings.ManualGains.Clone(), _selectedPresetName));
                break;
            case EqualizerMode.Auto:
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
            _equalizerSettings.Bypassed,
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