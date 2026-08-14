// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using System.Reactive;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using System.Windows.Input;
using Aurena.Core.Configuration;
using Aurena.Core.Equaliser;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.UI.Common;
using Aurena.UI.Icons;
using Avalonia.Threading;
using IconPacks.Avalonia.PhosphorIcons;
using ReactiveUI;

namespace Aurena.UI.Editors;

public class AudioProcessingEditorViewModel : EditorViewModel
{

    // The zero-curve preset; mutually exclusive with the others (see EnforceFlatExclusivity).
    private const string FlatPresetName = "Flat";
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

    private readonly EqualiserSettings _equaliserSettings;
    private readonly Subject<Unit> _gainChanged = new();
    private readonly IDisposable _gainPersistSubscription;
    private readonly IDisposable _gainsAppliedSubscription;
    private readonly LoudnessSettings _loudnessSettings;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IEqualiserPresetCatalog _presetCatalog;
    private readonly VuMeterSettings _vuMeterSettings;
    private GenreBlendStrategy _autoStrategy;
    private bool _bypassed;
    private int _crossfadeDurationSeconds;
    private bool _crossfadeEnabled;
    private bool _loudnessEnabled;
    private int _loudnessFallbackGainDb;
    private LoudnessGainMode _loudnessMode;
    private int _loudnessPreAmpDb;
    private bool _loudnessPreventClipping;
    private EqualiserMode _mode;
    private bool _pinkNoiseCorrection;

    private bool _showVuMeter;

    // Parameterless constructor for the Avalonia designer
    public AudioProcessingEditorViewModel() : this(new NullMessageBus(), new CrossfadeSettings(), new VuMeterSettings(),
        new EqualiserSettings(), new LoudnessSettings(), new JsonEqualiserPresetCatalog(),
        new VuMeterViewModel(new NullMessageBus(), Dispatcher.UIThread, new VuMeterSettings()), Dispatcher.UIThread)
    {
    }

    public AudioProcessingEditorViewModel(
        IMemoryMessageBus messageBus,
        CrossfadeSettings crossfadeSettings,
        VuMeterSettings vuMeterSettings,
        EqualiserSettings equaliserSettings,
        LoudnessSettings loudnessSettings,
        IEqualiserPresetCatalog presetCatalog,
        VuMeterViewModel vuMeterViewModel,
        IDispatcher dispatcher)
        : base(dispatcher)
    {
        _messageBus = messageBus;
        _vuMeterSettings = vuMeterSettings;
        _equaliserSettings = equaliserSettings;
        _loudnessSettings = loudnessSettings;
        _presetCatalog = presetCatalog;
        _crossfadeEnabled = crossfadeSettings.Enabled;
        _crossfadeDurationSeconds = crossfadeSettings.DurationSeconds;
        _pinkNoiseCorrection = vuMeterSettings.PinkNoiseCorrection;
        _showVuMeter = vuMeterSettings.ShowEqVuMeter;
        _mode = equaliserSettings.Mode;
        _bypassed = equaliserSettings.Bypassed;
        _autoStrategy = equaliserSettings.AutoStrategy;
        _loudnessEnabled = loudnessSettings.Enabled;
        _loudnessMode = loudnessSettings.Mode;
        _loudnessPreAmpDb = loudnessSettings.PreAmpDb;
        _loudnessPreventClipping = loudnessSettings.PreventClipping;
        _loudnessFallbackGainDb = loudnessSettings.FallbackGainDb;

        VuMeter = vuMeterViewModel;

        var saved = equaliserSettings.SelectedPresetNames.ToHashSet(StringComparer.OrdinalIgnoreCase);
        PresetOptions = presetCatalog.Presets
            .Select(p => new PresetOption(p.Name, saved.Contains(p.Name), OnPresetToggled))
            .ToArray();

        // Bypassed seeds flat (the saved curve is preserved in settings and restored on un-bypass).
        var seedGains = _bypassed ? Array.Empty<double>() : equaliserSettings.ManualGains;
        Bands = BandDefinitions
            .Select((band, i) => new EqualiserBand(i, band.Label, band.Description, OnBandGainChanged,
                GainAt(seedGains, i)))
            .ToArray();

        _gainPersistSubscription = _gainChanged
            .Throttle(GainPersistDelay)
            .Subscribe(_ => PersistEqualiserSettings());

        // The sliders mirror whatever curve gets applied — a preset pick here, or auto-mode elsewhere.
        _gainsAppliedSubscription = _messageBus.Subscribe<EqualiserGainsChangedEvent>(OnGainsApplied);

        ResetCommand = ReactiveCommand.Create(ResetAllBands);
        SetModeCommand = ReactiveCommand.Create<EqualiserMode>(SetMode);
        // Publishes the library-wide loudness request; each source that can analyse subscribes and submits
        // its own background workflow (the host never names a plugin). Progress/cancel show on Workflows.
        AnalyseLibraryLoudnessCommand = ReactiveCommand.Create(
            () => _messageBus.Publish(new AnalyseLibraryLoudnessRequestedEvent()));
    }

    /// <summary>The presets shown in the Manual-mode picker, each tickable to blend into the curve.</summary>
    internal IReadOnlyList<PresetOption> PresetOptions { get; }

    /// <summary>Caption for the picker button — the blended preset names, or "Custom" when none are ticked.</summary>
    public string PresetSummary
    {
        get
        {
            var names = SelectedPresetNames;
            return names.Length > 0 ? string.Join(" + ", names) : "Custom";
        }
    }

    // Ticked presets in catalog order; the order also drives the blended label ("Rock + Jazz").
    private ImmutableArray<string> SelectedPresetNames
        => [..PresetOptions.Where(o => o.IsSelected).Select(o => o.Name)];

    /// <summary>The ticked preset names, for the picker tooltip's list.</summary>
    public IReadOnlyList<string> SelectedGenres => SelectedPresetNames;

    /// <summary>True when at least one preset is ticked (drives the tooltip's list vs "custom" note).</summary>
    public bool HasSelectedGenres => PresetOptions.Any(o => o.IsSelected);

    public EqualiserMode Mode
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
            _equaliserSettings.Mode = value;
            ApplyMode();
            PublishEqualiserSettings();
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
            this.RaisePropertyChanged(nameof(CanEditEqualiser));
            _equaliserSettings.Bypassed = value;
            ApplyBypass();
            PublishEqualiserSettings();
        }
    }

    // Checked-state for the Manual/Auto radio buttons — both read false while bypassed so the buttons
    // deactivate. The Manual/Auto choice itself is untouched (held in _mode) so it can be restored.
    public bool IsManual => !_bypassed && _mode == EqualiserMode.Manual;
    public bool IsAuto => !_bypassed && _mode == EqualiserMode.Auto;

    // Drives IsEnabled for the mode buttons, the reset button and the bands while bypassed.
    public bool CanEditEqualiser => !_bypassed;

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
            _equaliserSettings.AutoStrategy = value;
            PublishEqualiserSettings();
        }
    }

    public GenreBlendStrategy[] AutoStrategies { get; } = Enum.GetValues<GenreBlendStrategy>();

    public ICommand SetModeCommand { get; }

    public ICommand AnalyseLibraryLoudnessCommand { get; }

    public VuMeterViewModel VuMeter { get; }

    public override IconDescriptor Icon => PackIconPhosphorIconsKind.Equalizer;
    public override string FriendlyName => "Audio Processing";
    public override string EditorName => "AudioProcessing";
    public override EditorGroup EditorGroup => EditorGroup.Presentation;

    internal EqualiserBand[] Bands { get; }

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

    public bool LoudnessEnabled
    {
        get => _loudnessEnabled;
        set
        {
            this.RaiseAndSetIfChanged(ref _loudnessEnabled, value);
            _loudnessSettings.Enabled = value;
            PublishLoudnessSettings();
        }
    }

    public LoudnessGainMode LoudnessMode
    {
        get => _loudnessMode;
        set
        {
            if (_loudnessMode == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref _loudnessMode, value);
            _loudnessSettings.Mode = value;
            PublishLoudnessSettings();
        }
    }

    public LoudnessGainMode[] LoudnessModes { get; } = Enum.GetValues<LoudnessGainMode>();

    public int LoudnessPreAmpDb
    {
        get => _loudnessPreAmpDb;
        set
        {
            var clamped = Math.Clamp(value, -15, 15);
            this.RaiseAndSetIfChanged(ref _loudnessPreAmpDb, clamped);
            _loudnessSettings.PreAmpDb = clamped;
            PublishLoudnessSettings();
        }
    }

    public bool LoudnessPreventClipping
    {
        get => _loudnessPreventClipping;
        set
        {
            this.RaiseAndSetIfChanged(ref _loudnessPreventClipping, value);
            _loudnessSettings.PreventClipping = value;
            PublishLoudnessSettings();
        }
    }

    public int LoudnessFallbackGainDb
    {
        get => _loudnessFallbackGainDb;
        set
        {
            var clamped = Math.Clamp(value, -15, 15);
            this.RaiseAndSetIfChanged(ref _loudnessFallbackGainDb, clamped);
            _loudnessSettings.FallbackGainDb = clamped;
            PublishLoudnessSettings();
        }
    }

    private static double GainAt(ReadOnlySpan<double> gains, int index)
        => index >= 0 && index < gains.Length ? gains[index] : 0;

    private void OnBandGainChanged(int bandIndex, double gain)
    {
        // A manual drag drops out of Auto into Manual (the drag itself is the new curve, so don't
        // re-apply a mode curve over it) and means it no longer matches any preset — untick the picker.
        // Apply to the engine immediately; debounce the settings file write.
        DropToManualOnEdit();
        ClearSelectedPresets();
        _messageBus.Publish(new EqualiserBandChangedEvent(bandIndex, gain));
        _gainChanged.OnNext(Unit.Default);
    }

    private void DropToManualOnEdit()
    {
        if (_mode == EqualiserMode.Manual)
        {
            return;
        }

        this.RaiseAndSetIfChanged(ref _mode, EqualiserMode.Manual, nameof(Mode));
        this.RaisePropertyChanged(nameof(IsManual));
        this.RaisePropertyChanged(nameof(IsAuto));
        _equaliserSettings.Mode = EqualiserMode.Manual;
    }

    // Ticking or unticking any preset is a manual choice. Blend the ticked presets into one curve and
    // apply it (the engine takes it and our own subscription moves the sliders); unticking the last one
    // falls back to Flat so the flyout always has exactly one preset active. Refresh caption and persist.
    private void OnPresetToggled(PresetOption toggled)
    {
        EnforceFlatExclusivity(toggled);
        SelectFlatIfNothingSelected();
        var names = SelectedPresetNames;
        DropToManualOnEdit();

        if (names.Length > 0)
        {
            var presets = names.Select(_presetCatalog.Find).OfType<EqualiserPreset>().ToArray();
            var gains = PresetGainBlender.Average(presets);
            _equaliserSettings.ManualGains = gains;
            _messageBus.Publish(new EqualiserGainsChangedEvent([..gains], string.Join(" + ", names)));
        }

        RaiseSelectionDisplayChanged();
        PublishEqualiserSettings();
    }

    // Unticking the last preset in the flyout would leave nothing selected; rather than fall through to
    // an untracked "Custom" curve, snap to Flat (its zero curve is then applied like any other pick).
    private void SelectFlatIfNothingSelected()
    {
        if (PresetOptions.Any(o => o.IsSelected))
        {
            return;
        }

        var flat = PresetOptions.FirstOrDefault(o =>
            string.Equals(o.Name, FlatPresetName, StringComparison.OrdinalIgnoreCase));
        flat?.SetSelectedSilent(true);
    }

    // "Flat" is the zero curve — blending it with anything just attenuates that curve, which is never
    // what the user means. So it's mutually exclusive: ticking Flat clears the rest; ticking anything
    // else clears Flat. Done silently (no re-entrant toggle callback) before we read the selection.
    private void EnforceFlatExclusivity(PresetOption toggled)
    {
        if (!toggled.IsSelected)
        {
            return;
        }

        var flatToggled = string.Equals(toggled.Name, FlatPresetName, StringComparison.OrdinalIgnoreCase);
        foreach (var option in PresetOptions)
        {
            var isFlat = string.Equals(option.Name, FlatPresetName, StringComparison.OrdinalIgnoreCase);
            if (option != toggled && option.IsSelected && (flatToggled || isFlat))
            {
                option.SetSelectedSilent(false);
            }
        }
    }

    // A click on the active radio is a no-op on the mode, but the click still visually un-checks the
    // ToggleButton; re-assert the bound state so it snaps back (and stays a "one is always on" pair).
    private void SetMode(EqualiserMode mode)
    {
        // Choosing a mode also lifts bypass — the Manual/Auto buttons double as the way out of bypass.
        // Set the mode first (the engine stays flat while bypassed), then dropping bypass applies it.
        Mode = mode;
        IsBypassed = false;
        this.RaisePropertyChanged(nameof(IsManual));
        this.RaisePropertyChanged(nameof(IsAuto));
    }

    // Toggling bypass on flattens the engine (the sliders follow via OnGainsApplied); toggling it off
    // re-applies whatever mode was engaged. The saved curve/mode in settings are never disturbed.
    private void ApplyBypass()
    {
        if (_bypassed)
        {
            _messageBus.Publish(new EqualiserGainsChangedEvent([..new double[EqualiserSettings.BandCount]], "Bypass"));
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
            case EqualiserMode.Manual:
                var names = SelectedPresetNames;
                var label = names.Length > 0 ? string.Join(" + ", names) : null;
                _messageBus.Publish(new EqualiserGainsChangedEvent([.._equaliserSettings.ManualGains], label));
                break;
            case EqualiserMode.Auto:
                break;
        }
    }

    private void OnGainsApplied(EqualiserGainsChangedEvent e)
    {
        // May arrive off the UI thread (auto-mode publishes from a track-change handler).
        OnUi(() =>
        {
            foreach (var band in Bands)
            {
                band.SetGainSilent(GainAt(e.Gains.AsSpan(), band.BandIndex));
            }
        });
    }

    private void ClearSelectedPresets()
    {
        var changed = false;
        foreach (var option in PresetOptions.Where(o => o.IsSelected))
        {
            // Silent: the manual drag already published the curve; this just unticks the picker.
            option.SetSelectedSilent(false);
            changed = true;
        }

        if (changed)
        {
            RaiseSelectionDisplayChanged();
        }
    }

    // The picker caption and tooltip all read off the ticked set, so refresh them together.
    private void RaiseSelectionDisplayChanged()
    {
        this.RaisePropertyChanged(nameof(PresetSummary));
        this.RaisePropertyChanged(nameof(SelectedGenres));
        this.RaisePropertyChanged(nameof(HasSelectedGenres));
    }

    private void PersistEqualiserSettings()
    {
        _equaliserSettings.ManualGains = Bands.Select(b => b.Gain).ToArray();
        PublishEqualiserSettings();
    }

    private void PublishEqualiserSettings()
    {
        _equaliserSettings.SelectedPresetNames = [..SelectedPresetNames];
        _messageBus.Publish(new EqualiserSettingsChangedEvent(
            _equaliserSettings.Bypassed,
            _equaliserSettings.Mode,
            _equaliserSettings.AutoStrategy,
            SelectedPresetNames,
            [.._equaliserSettings.ManualGains]));
    }

    private void PublishCrossfadeSettings()
    {
        _messageBus.Publish(new CrossfadeSettingsChangedEvent(_crossfadeEnabled, _crossfadeDurationSeconds));
    }

    private void PublishLoudnessSettings()
    {
        _messageBus.Publish(new LoudnessSettingsChangedEvent(
            _loudnessSettings.Enabled,
            _loudnessSettings.Mode,
            _loudnessSettings.PreAmpDb,
            _loudnessSettings.PreventClipping,
            _loudnessSettings.FallbackGainDb));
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
            => Disposable.Empty;

        public IDisposable SubscribeAsync<T>(Func<T, Task> handler)
            => Disposable.Empty;

        public void Publish<T>(T domainEvent) where T : class
        {
        }

        public void PublishSync<T>(T domainEvent) where T : class
        {
        }
    }
}