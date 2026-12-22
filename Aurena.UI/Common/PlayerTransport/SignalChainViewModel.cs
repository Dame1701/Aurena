// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.ComponentModel;
using System.Globalization;
using System.Reactive.Disposables;
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Avalonia.Threading;
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;
using ReactiveUI;

namespace Aurena.UI.Common;

/// <summary>
///     The transport's signal-chain strip: what the playing track is, what the bus is carrying it in, and
///     what is being done to it on the way — resampling, equalisation (and its oversampling), loudness
///     normalisation.
///     <para>
///         Everything here is reported by the stage that actually did it, never inferred from the settings:
///         the bus format is what the pipeline adopted (not what was asked for), the source is what the
///         engine opened, and the loudness gain is the figure applied after pre-amp and clip-prevention.
///         The settings cannot answer any of this once the playing file picks the rate, which is the
///         reason the strip exists.
///     </para>
///     <para>
///         Bit-perfect output is where that rule earns its keep. It takes the equaliser and the fader out
///         of the chain and forces the loudness gain to 1, and it does so without any of those stages
///         being reconfigured — the curve and the measured gain are exactly what they were. A strip that
///         read the settings would go on printing both, directly alongside a marker attesting that
///         nothing alters the samples. So the mode gates them here, and the tooltip says which mode took
///         them, because a stage that vanishes without explanation reads as a bug.
///     </para>
///     <para>
///         The source and loudness lines are matched to the now-playing track by id rather than taken on
///         arrival: a source can be reported asynchronously (the album engine probes the file off its load
///         path), so a fast skip can land one engine's answer after the next track has already started.
///         Holding the last report and matching it against the current track makes the strip self-correcting
///         in both orders — a report that arrives early is kept until its track starts, and one that arrives
///         for a track that has been skipped past is never shown.
///     </para>
/// </summary>
public class SignalChainViewModel : ViewModelBase
{
    // More than one track is reported at a time: a gapless or crossfaded advance preloads the NEXT track
    // while this one is still playing, and that preload reports its own source. Keeping only the latest
    // report would let the preload displace the playing track's — which blanks the strip mid-track — so the
    // last few are held and the one for the playing track is picked out by id. Two would do for the current
    // preload depth; four costs nothing and survives a deeper one.
    private const int TrackedReports = 4;

    private readonly IAudioProcessingAvailability _processing;
    private readonly Queue<PlayingSourceFormatChangedEvent> _sourceReports = new();
    private PcmFormat _outputFormat;
    private TrackId _currentTrackId;

    // The answer the readout is currently rendering. Held in a field rather than recomputed per getter
    // because it outlives the reports it came from: see ResolveSource.
    private AudioSourceFormat? _shownSource;
    private int _deviceSampleRate;

    // How wide the device is carrying samples, 0 where the platform cannot say. Held only to tell the two
    // ways bit-perfect can fall short apart — a wrong rate and a narrowed sample read identically from the
    // state alone, and a tooltip naming the wrong one sends a listener to fix something that is not broken.
    private int _deviceSampleWidth;
    private LoudnessGainAppliedEvent? _lastLoudness;
    private bool _oversampleEqualiser;
    private BitPerfectState _bitPerfect;

    // What the equaliser is configured with and what normalisation measured for this track — which is a
    // different question from whether either is being applied. Bit-perfect output takes the equaliser
    // element out of the chain and forces the loudness gain to 1, and leaves both settings exactly where
    // they were, so the strip holds the values and decides separately whether to show them.
    private string? _equaliserCurve;
    private string? _measuredLoudness;

    public SignalChainViewModel(
        IMemoryMessageBus messageBus,
        IDispatcher dispatcher,
        AudioOutputSettings outputSettings,
        IOutputDeviceRate deviceRate,
        IAudioProcessingAvailability processing)
        : base(dispatcher, messageBus)
    {
        _processing = processing;

        // Which stages are in force is not this class's rule to state — it shares the answer with the
        // fader and with anything else that asks, so the strip cannot drift from the controls. Observed
        // rather than re-derived from the output event: both come from the same publish, and taking it
        // from here means the strip can never render a stage the fader has already given up on.
        _processing.PropertyChanged += OnProcessingAvailabilityChanged;
        Disposables.Add(Disposable.Create(
            () => _processing.PropertyChanged -= OnProcessingAvailabilityChanged));

        // Seeded until the first format lands, exactly as the Output editor is: nothing is playing yet, so
        // the settings and the hardware are all there is to say. The device is asked directly here rather
        // than waited for, because the event that carries it only arrives when something changes and the
        // strip is on screen before that.
        _deviceSampleRate = deviceRate.CurrentSampleRate();
        _outputFormat = outputSettings.StartupOutputFormat(_deviceSampleRate);

        SubscribeOnUi<AudioOutputFormatChangedEvent>(OnBusFormatChanged);
        SubscribeOnUi<PlayingSourceFormatChangedEvent>(OnSourceFormatChanged);
        SubscribeOnUi<LoudnessGainAppliedEvent>(OnLoudnessGainApplied);
        SubscribeOnUi<EqualiserGainsChangedEvent>(OnEqualiserGainsChanged);
        SubscribeOnUi<MediaEngineTrackChangedEvent>(OnTrackChanged);

        // The mode is the one thing here that cannot be seeded from the settings and the hardware: whether
        // the device granted sole use is the output's answer, not a reading of what was asked for. So it
        // is asked for — after the subscriptions, and asked rather than waited for, because the output
        // settles before this is built and says nothing again until something changes.
        messageBus.Publish(new OutputAnnouncementRequestedEvent(EvenIfUnchanged: true));
    }

    // The readout is split into values and their units rather than pre-formatted strings, because the view
    // accents the values: the numbers are what the eye is looking for, and "kHz"/"bit" are only there to say
    // what the number means. A part a source genuinely hasn't got reads null and its run is not shown at all
    // — a lossy codec has no bit depth, and a synthesised tune has no rate of its own.

    /// <summary>The playing file's format as a listener names it — "MP3", "FLAC", "SID".</summary>
    public string? SourceCodec { get; private set; }

    /// <summary>The source's rate in kHz — "44.1" — or null when it has no rate of its own.</summary>
    public string? SourceRate { get; private set; }

    /// <summary>The source's bit depth — "16" — or null when its samples are not quantised to one.</summary>
    public string? SourceDepth { get; private set; }

    /// <summary>Whether anything is known about the playing track's source at all.</summary>
    public bool HasSource { get; private set; }

    public bool HasSourceCodec => SourceCodec is not null;

    public bool HasSourceRate => SourceRate is not null;

    public bool HasSourceDepth => SourceDepth is not null;

    /// <summary>The bus rate in kHz — what the pipeline actually settled on, not what was configured.</summary>
    public string OutputRate => Khz(_outputFormat.SampleRate);

    /// <summary>
    ///     The bus depth — the bits that carry signal, not the width of the container they travel in.
    ///     The two differ for <c>S24_32LE</c>, 24 bits in four bytes, which is exactly what the bus
    ///     carries in bit-perfect output for a 24-bit FLAC: deriving this from the byte width would print
    ///     "32 bit" for it, overstating by a third the one number the mode exists to preserve.
    /// </summary>
    public string OutputDepth
        => _outputFormat.SampleFormat.SignificantBits().ToString(CultureInfo.InvariantCulture);

    /// <summary>Names the encoding alongside the width, because 32-bit float is not 32-bit integer.</summary>
    public string OutputDepthUnit => _outputFormat.SampleFormat.IsFloat() ? "bit float" : "bit";

    /// <summary>The rate the hardware is running at, shown only when it is not the rate we are sending it.</summary>
    public string DeviceRate => Khz(_deviceSampleRate);

    /// <summary>
    ///     Whether the OS is converting on the way out — the last resample in the chain and the one Aurena
    ///     does not perform. Hidden when the two match, because then the stage does nothing and the strip
    ///     has better uses for the width; the tooltip names the device rate either way.
    /// </summary>
    public bool IsDeviceConverting => _deviceSampleRate > 0 && _deviceSampleRate != _outputFormat.SampleRate;

    /// <summary>
    ///     Whether the device is carrying fewer bits than the file has. The other way bit-perfect falls
    ///     short, and indistinguishable from a refused rate in the state alone — which is why the width is
    ///     carried at all. False wherever the width could not be read: a stage nobody measured is not one
    ///     to accuse. False too for a float bus, which was never quantised to a depth and so has no bits
    ///     to lose. In bit-perfect nothing is pinned, so the output format is the file's own.
    /// </summary>
    private bool DeviceIsNarrowing
        => !_outputFormat.SampleFormat.IsFloat()
           && _deviceSampleWidth > 0
           && _deviceSampleWidth < _outputFormat.SampleFormat.SignificantBits();

    /// <summary>
    ///     Whether the source is being resampled on its way to the bus. False when the rates match and when
    ///     the source has no rate of its own to resample from (synthesis renders at the bus rate directly).
    /// </summary>
    public bool IsResampling => SourceSampleRate > 0 && SourceSampleRate != _outputFormat.SampleRate;

    /// <summary>
    ///     What bit-perfect output is actually achieving, in one word. Null when it is switched off, so the
    ///     strip carries nothing about a mode nobody asked for.
    ///     <para>
    ///         The word changes with the outcome and not with the setting: it says "Bit-perfect" only where
    ///         every stage that could have altered the samples has confirmed it did not, and the outcome
    ///         that did not reach that says the weaker thing rather than dressing itself up as the strong
    ///         one. Where the mode was reached, the qualifier names how the device is held — and both
    ///         reached outcomes carry one, because the samples Aurena sends are identical either way and a
    ///         qualifier on only one of them read as the word being taken away rather than as the device
    ///         being shared. The seal grades the mode itself and does not split the two.
    ///     </para>
    /// </summary>
    public string? BitPerfectLabel => _bitPerfect switch
    {
        BitPerfectState.BitPerfect => "Bit-perfect · exclusive",
        BitPerfectState.Unaltered => "Bit-perfect · shared",
        BitPerfectState.SystemConverting => "Converted",
        _ => null
    };

    public bool HasBitPerfect => BitPerfectLabel is not null;

    /// <summary>
    ///     Whether the mode was reached — the chain altered nothing and the device is on the file's rate.
    ///     The marker is accented for that and dim when the device refused, because the accent grades the
    ///     mode and the word says how the device is held.
    /// </summary>
    public bool IsBitPerfectReached => _bitPerfect is BitPerfectState.BitPerfect or BitPerfectState.Unaltered;

    /// <summary>
    ///     The marker's glyph, which grades the mode and leaves the hold to the word beside it. A seal of
    ///     approval over "Converted" would be the badge contradicting the label it sits next to — that
    ///     outcome is the mode asking and being refused, so it wears the warning seal instead.
    /// </summary>
    public IconDescriptor BitPerfectIcon => _bitPerfect switch
    {
        // Refused: the mode asked and the device would not move, so the system is converting anyway.
        BitPerfectState.SystemConverting => PackIconPhosphorIconsKind.SealWarning,

        // Reached, exclusively or shared alike. The seal does not split these two: the word already does,
        // and a check that came and went as the device was shared said the difference a second time in a
        // way that read as the mode being lost rather than as the device being shared.
        _ => PackIconPhosphorIconsKind.SealCheck
    };

    // Whether the sample-altering stages are out of the chain. The shared answer, not this class's own
    // reading of the mode: the strip names the mode (that is its job) but does not get to decide
    // separately what the mode suspends.
    private bool IsChainBypassed => !_processing.IsAvailable;

    /// <summary>
    ///     The EQ curve <i>in force</i>, e.g. "Rock + Jazz" — null when the equaliser is bypassed, whether
    ///     by its own Off or by bit-perfect output having taken the element out of the chain. The strip
    ///     reports the stage that ran, and in that mode this one did not.
    /// </summary>
    public string? EqualiserLabel => IsChainBypassed ? null : _equaliserCurve;

    /// <summary>Shown beside the EQ label: the equaliser is running at double the bus rate.</summary>
    public bool IsEqualiserOversampled => EqualiserLabel is not null && _oversampleEqualiser;

    public bool HasEqualiser => EqualiserLabel is not null;

    /// <summary>
    ///     The gain normalisation is <i>applying</i> to this track, e.g. "−6.2" — null when it is off, and
    ///     null in bit-perfect output, where the coordinator still measures and publishes (it does not
    ///     know about the mode) but the bridge forces the gain to 1 and never applies it.
    /// </summary>
    public string? LoudnessGain => IsChainBypassed ? null : _measuredLoudness;

    public bool HasLoudness => LoudnessGain is not null;

    /// <summary>
    ///     The playing file spelled out — "FLAC · 44.1 kHz · 16 bit · stereo" — for somewhere with room for
    ///     it, as opposed to the strip's shorthand. Says so plainly when there is nothing to describe.
    /// </summary>
    public string PlayingSummary => HasSource ? SourceDetail() : SampleRateText.NothingPlaying;

    /// <summary>The whole chain spelled out, for the hover tooltip the strip's shorthand stands in for.</summary>
    public string ChainDetail
    {
        get
        {
            var lines = new List<string>
            {
                $"Source: {SourceDetail()}",
                $"Output: {OutputRate} kHz · {OutputDepth} {OutputDepthUnit} · {Channels(_outputFormat.ChannelCount)}",
                IsResampling
                    ? "Resampled to the output rate"
                    : "Not resampled — the output is already at the playing file's rate",
                DeviceDetail()
            };

            if (BitPerfectDetail() is { } bitPerfect)
            {
                lines.Add(bitPerfect);
            }

            if (EqualiserDetail() is { } equaliser)
            {
                lines.Add(equaliser);
            }

            if (LoudnessDetail() is { } loudness)
            {
                lines.Add(loudness);
            }

            return string.Join(Environment.NewLine, lines);
        }
    }

    private int SourceSampleRate => _shownSource?.SampleRate ?? 0;

    // The report for the track actually playing, newest first — a track reported twice (a re-load, or a
    // preload that then became current) is described by its latest report.
    //
    // Between a track change and that track's first report there is no answer to give: an engine only
    // learns what a file is once its pipeline prerolls, which is after the change reaches here. Clearing
    // the readout for that gap is what made it blink to a dash and back on every skip, so the previous
    // answer is held across it instead — replaced the moment the new track reports, and never held when
    // nothing is playing at all. A report that carries no format is still an answer ("could not tell") and
    // clears the readout like any other.
    private AudioSourceFormat? ResolveSource()
    {
        if (_currentTrackId == default)
        {
            return null;
        }

        var report = _sourceReports.LastOrDefault(report => report.TrackId == _currentTrackId);
        return report is not null ? report.Source : _shownSource;
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Bus event handlers (delivered on the UI thread by SubscribeOnUi)
    // ─────────────────────────────────────────────────────────────────────────

    private void OnBusFormatChanged(AudioOutputFormatChangedEvent e)
    {
        _outputFormat = e.OutputFormat;
        _deviceSampleRate = e.DeviceSampleRate;
        _deviceSampleWidth = e.DeviceSampleWidth;
        _oversampleEqualiser = e.EqualiserOversampled;
        _bitPerfect = e.BitPerfect;
        RaiseOutputChanged();
    }

    private void OnSourceFormatChanged(PlayingSourceFormatChangedEvent e)
    {
        _sourceReports.Enqueue(e);
        while (_sourceReports.Count > TrackedReports)
        {
            _sourceReports.Dequeue();
        }

        RaiseSourceChanged();
    }

    private void OnLoudnessGainApplied(LoudnessGainAppliedEvent e)
    {
        _lastLoudness = e;
        RaiseLoudnessChanged();
    }

    private void OnEqualiserGainsChanged(EqualiserGainsChangedEvent e)
    {
        _equaliserCurve = ToCurveLabel(e.SourceLabel);
        RaiseEqualiserChanged();
    }

    private void OnTrackChanged(MediaEngineTrackChangedEvent e)
    {
        var tracks = e.TrackCollection.OrderedTracks;
        _currentTrackId = e.NewTrackIndex >= 0 && e.NewTrackIndex < tracks.Count
            ? tracks[e.NewTrackIndex].Id
            : default;

        // Re-resolve rather than clear: a report for this track has often already arrived — the retro engine
        // publishes on the load path, ahead of the track change reaching here, and a preloaded track was
        // reported while the previous one was still playing — and the report for the track we just left must
        // stop being shown.
        RaiseSourceChanged();
        RaiseLoudnessChanged();
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Formatting
    // ─────────────────────────────────────────────────────────────────────────

    private void RaiseSourceChanged()
    {
        var source = _shownSource = ResolveSource();
        HasSource = source is not null;
        SourceCodec = source is { Codec: { Length: > 0 } codec } ? codec : null;
        SourceRate = source is { SampleRate: > 0 } rated ? Khz(rated.SampleRate) : null;
        SourceDepth = source is { BitDepth: > 0 } deep
            ? deep.BitDepth.ToString(CultureInfo.InvariantCulture)
            : null;

        this.RaisePropertyChanged(nameof(HasSource));
        this.RaisePropertyChanged(nameof(SourceCodec));
        this.RaisePropertyChanged(nameof(HasSourceCodec));
        this.RaisePropertyChanged(nameof(SourceRate));
        this.RaisePropertyChanged(nameof(HasSourceRate));
        this.RaisePropertyChanged(nameof(SourceDepth));
        this.RaisePropertyChanged(nameof(HasSourceDepth));
        this.RaisePropertyChanged(nameof(PlayingSummary));
        RaiseOutputChanged();
    }

    private void RaiseEqualiserChanged()
    {
        this.RaisePropertyChanged(nameof(EqualiserLabel));
        this.RaisePropertyChanged(nameof(HasEqualiser));
        this.RaisePropertyChanged(nameof(IsEqualiserOversampled));
        this.RaisePropertyChanged(nameof(ChainDetail));
    }

    private void RaiseLoudnessChanged()
    {
        _measuredLoudness =
            _lastLoudness is { IsNormalising: true } loudness && loudness.TrackId == _currentTrackId
                ? FormatGain(loudness.GainDb)
                : null;

        this.RaisePropertyChanged(nameof(LoudnessGain));
        this.RaisePropertyChanged(nameof(HasLoudness));
        this.RaisePropertyChanged(nameof(ChainDetail));
    }

    private void RaiseOutputChanged()
    {
        this.RaisePropertyChanged(nameof(OutputRate));
        this.RaisePropertyChanged(nameof(OutputDepth));
        this.RaisePropertyChanged(nameof(OutputDepthUnit));
        this.RaisePropertyChanged(nameof(DeviceRate));
        this.RaisePropertyChanged(nameof(IsDeviceConverting));
        this.RaisePropertyChanged(nameof(IsEqualiserOversampled));
        this.RaisePropertyChanged(nameof(ChainDetail));
        this.RaisePropertyChanged(nameof(IsResampling));
        this.RaisePropertyChanged(nameof(HasBitPerfect));
        this.RaisePropertyChanged(nameof(BitPerfectLabel));
        this.RaisePropertyChanged(nameof(IsBitPerfectReached));
        this.RaisePropertyChanged(nameof(BitPerfectIcon));
        this.RaisePropertyChanged(nameof(ChainDetail));
    }

    // The gated stages move when availability does, not when this class's own view of the mode does —
    // the equaliser's curve and the track's measured gain are exactly what they were a moment ago, and
    // what changed is whether either is in force.
    private void OnProcessingAvailabilityChanged(object? sender, PropertyChangedEventArgs e)
        => OnUi(() =>
        {
            RaiseEqualiserChanged();
            this.RaisePropertyChanged(nameof(LoudnessGain));
            this.RaisePropertyChanged(nameof(HasLoudness));
            this.RaisePropertyChanged(nameof(ChainDetail));
        });

    // The equaliser line. Bypassed by the mode it names the mode: dropping a stage the user deliberately
    // configured without saying why sends them looking for a bug, and the shorthand has no room to say it.
    private string? EqualiserDetail()
    {
        if (_equaliserCurve is not { } curve)
        {
            return null;
        }

        if (IsChainBypassed)
        {
            return $"Equaliser: {curve} — bypassed by bit-perfect output";
        }

        return IsEqualiserOversampled ? $"Equaliser: {curve}, oversampled ×2" : $"Equaliser: {curve}";
    }

    // The loudness line, and the same courtesy. "Measured, not applied" rather than silence: the figure is
    // real and was worth the analysis, it is simply not in force while the mode is.
    private string? LoudnessDetail()
    {
        if (_measuredLoudness is not { } gain)
        {
            return null;
        }

        return IsChainBypassed
            ? $"Loudness: {gain} dB measured, not applied — bit-perfect output"
            : $"Loudness: {gain} dB ({LoudnessOriginLabel(_lastLoudness?.Origin)})";
    }

    // What the marker stands for, spelled out — including, for each outcome short of the strong one,
    // which stage is the reason and what would close the gap. A listener who turned this on wants to know
    // whether they got it, and a one-word marker can only say so much.
    private string? BitPerfectDetail()
        => _bitPerfect switch
        {
            BitPerfectState.BitPerfect =>
                "Bit-perfect, on an exclusive device: the chain alters nothing, your device is on this "
                + "file's rate, and Aurena holds it — nothing else can mix into what it receives",
            BitPerfectState.Unaltered =>
                "Bit-perfect, on a shared device: the chain alters nothing and your device is on this "
                + "file's rate and sample width, but it is shared — your system volume or another "
                + "application can still change what you hear. Take exclusive control under "
                + "Audio Processing → Output to shut them out",
            BitPerfectState.SystemConverting => DeviceIsNarrowing
                ? $"Bit-perfect is on and your device is on this file's rate, but it is carrying "
                  + $"{_deviceSampleWidth}-bit samples and this file has "
                  + $"{_outputFormat.SampleFormat.SignificantBits()} — every sample is being cut down to fit "
                  + "on the way to the converter"
                : "Bit-perfect is on, but your device is not on this file's rate — it refused the change, "
                  + "or this platform cannot make it — so the system is converting on the way out",
            _ => null
        };

    // The stage Aurena does not own. Naming it either way is the point: an audiophile wants to know the
    // hardware is receiving exactly what was sent as much as they want to be told when it is not.
    private string DeviceDetail()
        => _deviceSampleRate switch
        {
            <= 0 => "Device: rate unknown on this platform",
            _ when IsDeviceConverting =>
                $"Device: {DeviceRate} kHz — the system is converting on the way out",
            _ => $"Device: {DeviceRate} kHz — receiving exactly what Aurena sends"
        };

    private string SourceDetail()
    {
        if (_shownSource is not { } format)
        {
            return "unknown";
        }

        var parts = new List<string>();
        if (!string.IsNullOrEmpty(format.Codec))
        {
            parts.Add(format.Codec);
        }

        // A synthesised tune has no rate of its own — it is rendered at whatever it is asked for, which is
        // the rate leaving Aurena. Saying that rate is the point: "at the output rate" names a quantity the
        // reader would then have to go and find, when we are holding it.
        parts.Add(format.SampleRate > 0
            ? $"{Khz(format.SampleRate)} kHz"
            : $"rendered at {Khz(_outputFormat.SampleRate)} kHz");

        if (format.BitDepth > 0)
        {
            parts.Add($"{format.BitDepth} bit");
        }

        if (format.ChannelCount > 0)
        {
            parts.Add(Channels(format.ChannelCount));
        }

        return string.Join(" · ", parts);
    }

    // The gains event carries the source's own label: "Auto: …" from auto-mode, a preset name from the
    // dropdown, "Off" on bypass, or null for a hand-tweaked curve. The strip's equaliser icon says which
    // stage this is, so the label is just the curve.
    private static string? ToCurveLabel(string? sourceLabel)
        => sourceLabel switch
        {
            null => "Custom",
            "Off" => null, // bypassed — the stage isn't in the chain, so it isn't shown
            _ when sourceLabel.StartsWith("Auto:") => sourceLabel["Auto:".Length..].Trim(),
            _ => sourceLabel
        };

    // A true minus sign rather than a hyphen: this sits next to a "+" in the same strip at the same size.
    // The unit is not baked in — the view sets it alongside, so the figure alone can take the accent.
    private static string FormatGain(double gainDb)
        => $"{(gainDb < 0 ? "−" : "+")}{Math.Abs(gainDb).ToString("0.0", CultureInfo.InvariantCulture)}";

    private static string LoudnessOriginLabel(LoudnessOrigin? origin)
        => origin switch
        {
            LoudnessOrigin.DeepAnalysis => "measured from the audio",
            LoudnessOrigin.ReplayGainTag => "from a ReplayGain tag",
            LoudnessOrigin.AppleSoundCheck => "from a Sound Check tag",
            LoudnessOrigin.None => "provenance unknown",
            _ => "no measurement — the configured fallback"
        };

    private static string Khz(int sampleRate) => SampleRateText.Kilohertz(sampleRate);

    private static string Channels(int channelCount)
        => channelCount switch
        {
            1 => "mono",
            2 => "stereo",
            _ => $"{channelCount} channels"
        };
}
