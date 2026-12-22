// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using System.Reactive;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using System.Windows.Input;
using Aurena.Core;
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
    private int _outputRate;
    private bool _takesExclusiveControl;
    private IReadOnlyList<int> _deviceSupportedRates;
    private readonly IOutputDeviceRate _deviceRate;
    private PcmFormat _activeOutputFormat;
    private PcmFormat _busFormat;
    private bool _hasPlayed;
    private int _deviceSampleRate;
    private readonly IDisposable _outputFormatSubscription;
    private readonly IDisposable _outputSettingsSubscription;
    private readonly IDisposable _trackSubscription;

    // Parameterless constructor for the Avalonia designer
    public AudioProcessingEditorViewModel() : this(new NullMessageBus(), new CrossfadeSettings(), new VuMeterSettings(),
        new EqualiserSettings(), new LoudnessSettings(), new AudioOutputSettings(), new UnknownOutputDeviceRate(),
        new JsonEqualiserPresetCatalog(),
        new VuMeterViewModel(new NullMessageBus(), Dispatcher.UIThread, new VuMeterSettings()),
        new SignalChainViewModel(new NullMessageBus(), Dispatcher.UIThread, new AudioOutputSettings(),
            new UnknownOutputDeviceRate(),
            new AudioProcessingAvailability(new NullMessageBus(), Dispatcher.UIThread, new AudioOutputSettings())),
        Dispatcher.UIThread)
    {
    }

    public AudioProcessingEditorViewModel(
        IMemoryMessageBus messageBus,
        CrossfadeSettings crossfadeSettings,
        VuMeterSettings vuMeterSettings,
        EqualiserSettings equaliserSettings,
        LoudnessSettings loudnessSettings,
        AudioOutputSettings audioOutputSettings,
        IOutputDeviceRate deviceRate,
        IEqualiserPresetCatalog presetCatalog,
        VuMeterViewModel vuMeterViewModel,
        SignalChainViewModel signalChain,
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
        _outputRate = audioOutputSettings.OutputRate;
        _takesExclusiveControl = audioOutputSettings.TakesExclusiveControl;
        _deviceSupportedRates = deviceRate.SupportedSampleRates();

        // What the pipeline actually settled on, which when following the playing file is that file's rate
        // rather than anything picked here. Seeded with the startup format until the first track reports in.
        _deviceRate = deviceRate;
        _deviceSampleRate = deviceRate.CurrentSampleRate();
        _activeOutputFormat = audioOutputSettings.StartupOutputFormat(_deviceSampleRate);
        _busFormat = _activeOutputFormat;

        VuMeter = vuMeterViewModel;
        SignalChain = signalChain;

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
        _outputFormatSubscription = _messageBus.Subscribe<AudioOutputFormatChangedEvent>(OnOutputFormatChanged);

        // The output setting is not only ours to change: moving the device's rate in the system's own sound
        // settings releases a rate Aurena was holding, and the picker has to stop claiming to force one.
        _outputSettingsSubscription = _messageBus.Subscribe<AudioOutputSettingsChangedEvent>(e => OnUi(() =>
        {
            if (_outputRate == e.OutputRate && _takesExclusiveControl == e.TakesExclusiveControl)
            {
                return; // our own publish coming back
            }

            // The fields rather than the properties: the properties publish, and answering an announcement
            // with an identical one would bounce between here and the coordinator.
            _takesExclusiveControl = e.TakesExclusiveControl;
            this.RaiseAndSetIfChanged(ref _outputRate, e.OutputRate, nameof(OutputRate));
            RaiseOutputDependents();
        }));

        // The readout above is a dash until there is something to state, so it has to be told when
        // there is. Any track reaching an engine counts, playing or paused — the pipeline is running at
        // that file's rate either way.
        _trackSubscription = _messageBus.Subscribe<MediaEngineTrackChangedEvent>(_ => OnUi(() =>
        {
            if (_hasPlayed)
            {
                return;
            }

            _hasPlayed = true;
            this.RaisePropertyChanged(nameof(OutputSummary));
        }));

        ResetCommand = ReactiveCommand.Create(ResetAllBands);
        SetModeCommand = ReactiveCommand.Create<EqualiserMode>(SetMode);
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
    // Bypass is the user turning the curve off; bit-perfect output is the element not being in the chain
    // at all. Either way there is nothing here to edit, and one property answers for both.
    public bool CanEditEqualiser => !_bypassed && AudioProcessingAvailable;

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

    public VuMeterViewModel VuMeter { get; }

    /// <summary>
    ///     The transport's own chain read-out, shared rather than rebuilt: what is playing and what is
    ///     being done to it is one question, and it already has an answer that tracks the playing file
    ///     across engines and out-of-order reports.
    /// </summary>
    public SignalChainViewModel SignalChain { get; }

    public override IconDescriptor Icon => PackIconPhosphorIconsKind.Equalizer;
    public override string FriendlyName => "Audio Processing";
    public override string EditorName => "AudioProcessing";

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

    // ---- Output -------------------------------------------------------------------------------------
    //
    // Every one of these publishes the whole settings record, because the bridge applies them as one atomic
    // change — so a partial publish would restate the others at whatever the event carried.

    /// <summary>
    ///     The rates the picker offers: "follow the playing file" first, then the rates the device can run
    ///     at — its own where it can list them, the common hardware rates where it cannot.
    /// </summary>
    public IReadOnlyList<int> OutputRates =>
    [
        AudioOutputSettings.FollowDevice,
        ..AudioOutputSettings.SelectableRates(_deviceSupportedRates)
    ];

    /// <summary>
    ///     What the output should run at: a rate, <see cref="AudioOutputSettings.FollowPlayingFile" />, or
    ///     <see cref="AudioOutputSettings.FollowDevice" />.
    ///     <para>
    ///         Following the device is an entry in its own right rather than being displayed as the rate it
    ///         currently means. Showing it as that rate read well and was a trap: the picker binds two-way,
    ///         so the value the getter offered was written straight back through the setter, quietly turning
    ///         the default — which never touches the hardware — into an explicit pin that does.
    ///     </para>
    /// </summary>
    public int OutputRate
    {
        get => _outputRate;
        set
        {
            this.RaiseAndSetIfChanged(ref _outputRate, value);
            RaiseOutputDependents();
            PublishAudioOutputSettings();
        }
    }

    /// <summary>
    ///     Whether Aurena is taking charge of the device's rate, which is the thing worth warning about.
    ///     <para>
    ///         Deliberately not "differs from the rate it is on right now": once the device has been moved
    ///         the two match, and a warning that disappears at exactly that moment would never be seen by
    ///         the person whose machine is now being held at a rate they did not otherwise choose. It is
    ///         true for as long as the setting is in force, and false only for the default, which leaves
    ///         the device alone.
    ///     </para>
    /// </summary>
    public bool DrivesTheDeviceRate
        => CanDriveDeviceRate && _outputRate != AudioOutputSettings.FollowDevice;

    /// <summary>
    ///     Bit-perfect output: each file reaches the device as it is stored, and nothing in Aurena's chain
    ///     is left that could alter a sample.
    ///     <para>
    ///         It answers the rate question too — the device follows each file — so it is the same stored
    ///         setting as the picker, not a second one that could disagree with it. Turning it off returns
    ///         to the default rather than to whatever rate was chosen before, because the default is the
    ///         only answer that leaves the machine alone.
    ///     </para>
    /// </summary>
    public bool BitPerfect
    {
        get => _outputRate == AudioOutputSettings.BitPerfect;
        set
        {
            var wanted = value ? AudioOutputSettings.BitPerfect : AudioOutputSettings.FollowDevice;
            if (_outputRate == wanted)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref _outputRate, wanted, nameof(OutputRate));
            RaiseOutputDependents();
            PublishAudioOutputSettings();
        }
    }

    /// <summary>
    ///     Whether Aurena should take the device for itself, which is what turns "Aurena alters nothing"
    ///     into "nothing alters this". Forced on where a rate cannot be reached any other way, which is why
    ///     the getter answers for the platform rather than only for the stored choice.
    /// </summary>
    public bool TakesExclusiveControl
    {
        get => DeviceRateNeedsExclusiveAccess || _takesExclusiveControl;
        set
        {
            if (DeviceRateNeedsExclusiveAccess || _takesExclusiveControl == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref _takesExclusiveControl, value);
            this.RaisePropertyChanged(nameof(DeviceRateWarning));
            this.RaisePropertyChanged(nameof(ExclusiveControlDescription));
            PublishAudioOutputSettings();
        }
    }

    /// <summary>Whether this platform can put the device on a file's rate at all, and so offer the mode.</summary>
    public bool CanBeBitPerfect => CanDriveDeviceRate;

    /// <summary>
    ///     Whether the rate picker is still a question. Bit-perfect answers it — the device follows each
    ///     file — so the picker goes inert rather than sitting there offering a contradiction.
    /// </summary>
    public bool OutputRateSelectable => !BitPerfect;

    /// <summary>Whether the exclusive-control row has anything to say — it only applies to bit-perfect.</summary>
    public bool ShowsExclusiveControl => BitPerfect && CanBeBitPerfect;

    /// <summary>
    ///     Whether taking the device is a decision the listener makes. Where it is the only route to a rate
    ///     the tick is on and fixed, and the row explains itself rather than merely being greyed out.
    /// </summary>
    public bool CanChooseExclusiveControl => !DeviceRateNeedsExclusiveAccess;

    /// <summary>
    ///     What the row buys, or gives up, which differs by platform and by which way it is set. A line,
    ///     not a paragraph — the row's tooltip carries the bargain in full.
    ///     <para>
    ///         The off state earns a line of its own because "Shared", standing alone under a group header
    ///         that says "Bit-perfect output", reads as the mode having failed. It has not: the chain still
    ///         alters nothing and the device is still on the file's rate. Only the guarantee that nothing
    ///         else steps in is missing, so the line says what is still true before what is not — the same
    ///         order the transport strip keeps when it shows "Bit-perfect · shared" rather than a weaker
    ///         word.
    ///     </para>
    /// </summary>
    public string ExclusiveControlDescription
        => DeviceRateNeedsExclusiveAccess
            ? "No other way to reach a file's own rate on this system, so it is always on"
            : TakesExclusiveControl
                ? "Stops anything else mixing into what your DAC receives"
                : "Aurena still alters nothing — but your system volume or another app can";

    /// <summary>
    ///     Whether the parts of this page that work by changing samples can do anything. False under
    ///     bit-perfect output, where the equaliser, crossfading, loudness normalisation and the volume
    ///     fader all leave the chain — a mode that quietly kept any of them would not be what it says.
    /// </summary>
    public bool AudioProcessingAvailable => !BitPerfect;

    /// <summary>
    ///     Why those sections are inert, shown where they are rather than left to be worked out. The same
    ///     sentence the fader's tooltip gives, from the same place — a reader who meets this twice should
    ///     not have to work out whether they are being told two different things.
    ///     <para>
    ///         Only the wording is shared. Whether to show it is decided here from the setting rather
    ///         than from <c>IAudioProcessingAvailability</c>'s outcome, and deliberately: this page must
    ///         grey its own sections the instant the box is ticked, ahead of the pipeline reconfiguring,
    ///         where every other consumer wants the outcome.
    ///     </para>
    /// </summary>
    public string ProcessingDisabledReason
        => $"{AudioProcessingAvailability.BitPerfectReason} Turn it off under Output.";

    /// <summary>The warning itself, which differs in kind: one rate held, or a new rate every track.</summary>
    public string DeviceRateWarning
    {
        get
        {
            // A harder bargain than the shared one, and worth saying plainly: this is not "your other apps
            // follow along", it is "your other apps are silent".
            //
            // "Through this device" rather than "on this machine", because that is what is actually true:
            // both exclusive routes take one device, and an application explicitly routed to another output
            // carries on playing there. The overstatement was harmless until this mode existed to make a
            // precise claim, and a page that is precise about the audio should be precise about itself.
            if (BitPerfect)
            {
                return TakesExclusiveControl
                    ? "Aurena re-opens your device at each track's rate. While it plays, nothing else can "
                      + "play through this device."
                    : "Aurena sets your device's rate for each track it plays. That affects everything "
                      + "using this device.";
            }

            return DeviceRateNeedsExclusiveAccess
                ? "Aurena takes your device to run it at this rate. While it plays, nothing else can play "
                  + "through this device."
                : "Aurena holds your device at this rate. That affects everything using this device.";
        }
    }

    /// <summary>
    ///     The rate the device is on, for the picker's default entry — which names the rate it currently
    ///     means rather than making the reader find it on the row above. Zero where the platform cannot say.
    /// </summary>
    public int DeviceSampleRate => _deviceSampleRate;

    /// <summary>
    ///     Whether this platform lets an application choose the hardware's rate at all. Asked of the
    ///     platform rather than inferred from having a list of rates: Windows and Linux can take the device
    ///     exclusively without being able to enumerate what it accepts, and a warning that stayed hidden
    ///     there would be hiding the most invasive case of the three.
    /// </summary>
    public bool CanDriveDeviceRate => _deviceRate.RateControl != AudioDeviceRateControl.None;

    /// <summary>Whether choosing a rate here takes the device away from everything else on the machine.</summary>
    public bool DeviceRateNeedsExclusiveAccess
        => _deviceRate.RateControl == AudioDeviceRateControl.RequiresExclusiveOutput;

    /// <summary>The device's own rates, for the tooltip beside what it is currently running at.</summary>
    public string DeviceSupportedRatesSummary
        => _deviceSupportedRates.Count == 0
            ? string.Empty
            : string.Join(", ", _deviceSupportedRates.Select(SampleRateText.Kilohertz)) + " kHz";

    /// <summary>
    ///     The format the pipeline is actually running at, for the readout. This is the honest answer and
    ///     frequently not what the control above says: when following the playing file it picks the rate,
    ///     and the device can refuse what was asked for either way.
    /// </summary>
    /// <summary>
    ///     What the pipeline is processing — the playing file's own rate, in the float the mix, equaliser
    ///     and meter all work in. Deliberately the bus rather than the output: with a rate pinned the output
    ///     never moves, so reporting it here would restate the device row below and never change between
    ///     tracks. A dash until something has played, because until then the pipeline is not running at
    ///     anything and a number would be an invention.
    /// </summary>
    public string OutputSummary
        => _hasPlayed
            ? $"{SampleRateText.Kilohertz(_busFormat.SampleRate)} kHz · "
              + $"{SampleWidthText(_busFormat.SampleFormat)} · {ChannelLabel(_busFormat.ChannelCount)}"
            : SampleRateText.NothingPlaying;

    /// <summary>
    ///     What the hardware is running at, and whether the system is converting to get there. Only shown
    ///     when the platform can report it — an invented answer here would be worse than none.
    /// </summary>
    public string DeviceSummary
    {
        get
        {
            if (_deviceSampleRate != _activeOutputFormat.SampleRate)
            {
                return $"{SampleRateText.Kilohertz(_deviceSampleRate)} kHz · the system is converting from "
                       + $"{SampleRateText.Kilohertz(_activeOutputFormat.SampleRate)} kHz";
            }

            // Nothing converts on the way out — but something may have converted on the way through, and
            // that is worth naming here rather than leaving the reader to notice that the two rows above
            // disagree and work out who reconciled them.
            return _activeOutputFormat.SampleRate == _busFormat.SampleRate
                ? $"{SampleRateText.Kilohertz(_deviceSampleRate)} kHz · receiving exactly what Aurena sends"
                : $"{SampleRateText.Kilohertz(_deviceSampleRate)} kHz · Aurena converted from "
                  + $"{SampleRateText.Kilohertz(_busFormat.SampleRate)} kHz to match";
        }
    }

    public bool HasDeviceRate => _deviceSampleRate > 0;

    private static string ChannelLabel(int channelCount)
        => channelCount switch
        {
            1 => "mono",
            2 => "stereo",
            _ => $"{channelCount} channels"
        };

    // Snap a stored rate onto the list currently on offer — a device swapped for one with different rates
    // would otherwise leave the picker showing a selection that is no longer among its items.
    private void CoerceRateToSelectable()
    {
        var selectable = AudioOutputSettings.SelectableRates(_deviceSupportedRates);
        if (_outputRate <= 0 || selectable.Contains(_outputRate))
        {
            return;
        }

        // Set the field rather than the property: the caller publishes immediately after, and a second
        // publish here would ask the coordinator to reconfigure (and possibly re-rate the device) twice.
        this.RaiseAndSetIfChanged(
            ref _outputRate,
            AudioOutputSettings.NearestSupportedRate(_outputRate, selectable),
            nameof(OutputRate));
        PublishAudioOutputSettings();
    }

    private void OnOutputFormatChanged(AudioOutputFormatChangedEvent e)
        => OnUi(() =>
        {
            _activeOutputFormat = e.OutputFormat;
            _busFormat = e.BusFormat;
            _deviceSampleRate = e.DeviceSampleRate;

            // Re-read what the hardware offers, not just what it is on: this event is also how a device
            // being swapped reaches the editor, and a DAC plugged in mid-session offers its own rates.
            _deviceSupportedRates = _deviceRate.SupportedSampleRates();

            this.RaisePropertyChanged(nameof(OutputSummary));
            this.RaisePropertyChanged(nameof(DeviceSummary));
            this.RaisePropertyChanged(nameof(HasDeviceRate));
            this.RaisePropertyChanged(nameof(DeviceSampleRate));
            this.RaisePropertyChanged(nameof(CanDriveDeviceRate));
            this.RaisePropertyChanged(nameof(DrivesTheDeviceRate));
            this.RaisePropertyChanged(nameof(DeviceRateWarning));
            this.RaisePropertyChanged(nameof(DeviceSupportedRatesSummary));
            this.RaisePropertyChanged(nameof(OutputRates));
            this.RaisePropertyChanged(nameof(OutputRate));
            CoerceRateToSelectable();
        });

    private void PublishAudioOutputSettings()
        => _messageBus.Publish(new AudioOutputSettingsChangedEvent(_outputRate, TakesExclusiveControl));

    // Everything on the page that reads the output setting, raised together. One list rather than a
    // scattering of RaisePropertyChanged calls, because the setting is written from three places — the
    // picker, the tick, and the coordinator announcing that the user overruled us in the system's own
    // settings — and a property missed at one of them is a control left showing the wrong thing.
    private void RaiseOutputDependents()
    {
        this.RaisePropertyChanged(nameof(BitPerfect));
        this.RaisePropertyChanged(nameof(TakesExclusiveControl));
        this.RaisePropertyChanged(nameof(ShowsExclusiveControl));
        this.RaisePropertyChanged(nameof(OutputRateSelectable));
        this.RaisePropertyChanged(nameof(DrivesTheDeviceRate));
        this.RaisePropertyChanged(nameof(DeviceRateWarning));
        this.RaisePropertyChanged(nameof(ExclusiveControlDescription));
        this.RaisePropertyChanged(nameof(OutputSummary));
        this.RaisePropertyChanged(nameof(AudioProcessingAvailable));
        this.RaisePropertyChanged(nameof(CanEditEqualiser));
    }

    // What the bus is actually carrying. "32-bit float" was true for as long as everything was converted
    // into it; bit-perfect carries the file's own width, and a readout that still said float would be the
    // one untrue line on a page about altering nothing.
    private static string SampleWidthText(PcmSampleFormat format)
        => format switch
        {
            PcmSampleFormat.S16Le => "16-bit",
            PcmSampleFormat.S24Le or PcmSampleFormat.S24_32Le => "24-bit",
            PcmSampleFormat.S32Le => "32-bit",
            PcmSampleFormat.F32Le => "32-bit float",
            PcmSampleFormat.F64Le => "64-bit float",
            _ => string.Empty
        };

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