// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Audio.Pcm;
using Aurena.Core;
using Aurena.Core.Configuration;
using Gst;
using Gst.App;
using Microsoft.Extensions.Logging;
using Buffer = Gst.Buffer;
using DateTime = System.DateTime;
using GstState = Gst.State;
using Timer = System.Threading.Timer;

namespace Aurena.Audio.GStreamer;

public sealed class GStreamerPcmBridge : IDisposable, IPcmBridge, IPcmBusFormat, IPcmOutputControl
{
    private static readonly TimeSpan RecoveryThrottle = TimeSpan.FromSeconds(2);

    private readonly AppSrc _appSrc;
    private readonly Bus _bus;
    private readonly Element? _equaliser;
    private readonly GStreamerEqualiserController _equaliserController;
    private readonly Lock _lock = new();
    private readonly ILogger<GStreamerPcmBridge> _logger;
    private readonly Pipeline _pipeline;
    private readonly Element _sinkSource;

    // Held rather than local because its quality is a live setting: audioresample takes a new filter
    // quality as a plain property set, with no pipeline restart and no gap in the audio.
    private readonly Element _audioResample;

    // The output stage: a resample and the capsfilter that pins its rate. Every other element runs at the
    // bus rate — the playing file's own — and this pair is the single place a rate the user asked for is
    // imposed, so the conversion happens once, at the end, under the user's own resampler quality. With no
    // rate pinned the filter is wide open and the resample is a passthrough.
    private readonly Element _outputResample;
    private readonly Element _outputCaps;

    // The equaliser oversampling bracket: a capsfilter that pushes the rate up before the EQ, and a
    // resample + capsfilter that bring it back down after. Null when the runtime has no equaliser element,
    // in which case there is nothing to oversample.
    private readonly Element? _equaliserUpCaps;
    private readonly Element? _equaliserDownResample;
    private readonly Element? _equaliserDownCaps;
    private readonly GStreamerSpectrumProcessor _spectrumProcessor;

    // Builds the last element in the chain. The one place the platforms differ: macOS keeps an ordinary
    // sink and writes the device's rate, while Windows and Linux reach a rate by opening the device
    // exclusively, which is a different element entirely.
    private readonly IAudioSinkFactory _sinkFactory;

    // The user's fader, deliberately the LAST filter before the sink — downstream of the spectrum tap the
    // VU meter reads, so the bars show the track's own level rather than tracking the volume slider (and
    // keep moving while muted). Applying volume to the PCM before pushing it in would put the fader
    // upstream of that tap; see the note on the chain in the constructor.
    private readonly Element _volume;
    private Element _audioSink;

    // The shape of the PCM currently flowing through the appsrc. Not readonly: an unpinned output
    // re-points it at the incoming track's rate and rebuilds the pipeline around it (see ApplyBusFormat),
    // so every read goes through _lock alongside the rest of the control state.
    private PcmFormat _busFormat;

    // A bus format the streaming thread has asked for but the pipeline is not running at yet. Non-null
    // only between a provider reporting a format the bus does not match and the rebuild that adopts it.
    private PcmFormat? _pendingBusFormat;

    // The rate the device is fed, or 0 when it is fed whatever the bus is carrying. Only the output stage
    // reads it: the bus itself always follows the playing file.
    private int _fixedOutputRate;

    // The rate the device should be opened exclusively at, or 0 for the ordinary shared sink. Only set on
    // platforms that reach a rate that way; macOS leaves it at 0 and writes the device's rate instead.
    private int _exclusiveRate;

    // Set when an exclusive open failed, so the next rebuild does not keep trying and failing. Cleared
    // whenever the request changes, because a device that was busy a minute ago may be free now.
    private bool _exclusiveRefused;
    private bool _oversampleEqualiser;

    // Running time already pushed under earlier bus formats. PTS is derived from a sample count, which
    // cannot carry across a rate change, so a live switch banks the time so far here and restarts the
    // count in the new rate.
    private long _timeBaseNs;

    // Pending-discontinuity signal: control-thread writers raise it, the streaming thread drains it once
    // per OnNeedData to decide whether the next buffer gets BufferFlags.Discont. See AtomicFlag for why
    // the read-and-clear must be atomic.
    private AtomicFlag _discont;
    private float _fadeFactor;
    private byte[] _fadeLeftover = [];
    private IPcmSampleProvider? _fadeProvider;
    private bool _isDisposed;
    private bool _isMuted;
    private DateTime _lastRecoveryAttempt = DateTime.MinValue;
    private float _loudnessGain = 1f;
    private string? _outputDevice;
    private float _primaryFactor = 1f;

    // Per-slot carry-over from sample-aligning the crossfade mix: a provider pulled past the block
    // boundary leaves its surplus here for the next callback (see FitToBlock). Only ever non-empty
    // mid-crossfade; cleared whenever a slot's provider changes.
    private byte[] _primaryLeftover = [];

    private IPcmSampleProvider? _primaryProvider;
    private bool _recovering;
    private Timer? _recoveryRetryTimer;
    private bool _retryPending;

    // Running PTS sample counter. Incremented on the GStreamer streaming thread (OnNeedData /
    // PushSilence) and zeroed by Flush / RebuildPipeline on the control thread, so every access goes
    // through Interlocked — a plain read/modify here would lose an increment against a concurrent reset.
    private long _samplesWritten;
    private volatile bool _seekPending;
    // Ready, not Paused: the bridge holds the audio device closed until the first Play (see the ctor's
    // SetState(Ready) note). Recovery/rebuild targets _targetState, so this keeps the device deferred there too.
    private GstState _targetState = GstState.Ready;
    private float _volumeLevel = 1f;

    internal GStreamerPcmBridge(
        PcmFormat busFormat,
        int fixedOutputRate,
        IAudioSinkFactory sinkFactory,
        GStreamerEqualiserController equaliserController,
        GStreamerSpectrumProcessor spectrumProcessor,
        ILogger<GStreamerPcmBridge> logger)
    {
        _busFormat = busFormat;
        _fixedOutputRate = fixedOutputRate;
        _sinkFactory = sinkFactory;
        _equaliserController = equaliserController;
        _spectrumProcessor = spectrumProcessor;
        _logger = logger;

        _appSrc = new AppSrc(GStreamerNames.Elements.Source);
        _appSrc.Caps = Caps.FromString(GStreamerNames.RawPcmCaps(busFormat));
        _appSrc.Format = Format.Time;

        var audioConvert = GStreamerNames.Factories.AudioConvert.MakeRequired(GStreamerNames.Elements.Convert);
        _audioResample = GStreamerNames.Factories.AudioResample.MakeRequired(GStreamerNames.Elements.Resample);
        ApplyResamplerQuality(_audioResample);

        var spectrum = TryBuildSpectrum();

        _equaliser = GStreamerNames.Factories.Equaliser10Bands.MakeOptional(GStreamerNames.Elements.Equaliser);

        // The oversampling bracket only exists if there is an equaliser to bracket. Both filters are built
        // wide open (ANY caps), which makes them no-ops and the resample between them a passthrough, so an
        // unoversampled chain costs nothing but two elements that forward buffers untouched.
        if (_equaliser != null)
        {
            _equaliserUpCaps = GStreamerNames.Factories.CapsFilter
                .MakeRequired(GStreamerNames.Elements.EqualiserUpCaps);
            _equaliserDownResample = GStreamerNames.Factories.AudioResample
                .MakeRequired(GStreamerNames.Elements.EqualiserDownResample);
            _equaliserDownCaps = GStreamerNames.Factories.CapsFilter
                .MakeRequired(GStreamerNames.Elements.EqualiserDownCaps);
            ApplyResamplerQuality(_equaliserDownResample);
        }

        _outputResample = GStreamerNames.Factories.AudioResample
            .MakeRequired(GStreamerNames.Elements.OutputResample);
        _outputCaps = GStreamerNames.Factories.CapsFilter.MakeRequired(GStreamerNames.Elements.OutputCaps);
        ApplyResamplerQuality(_outputResample);

        _audioSink = _sinkFactory.Create(_outputDevice, _exclusiveRate);
        _pipeline = new Pipeline(GStreamerNames.Elements.Pipeline);

        var chain = new List<Element>
        {
            _appSrc,
            audioConvert,
            _audioResample
        };

        // Order matters: the down-conversion sits before the spectrum tap so the VU meter always reads the
        // stream at the bus rate, whether or not the equaliser is running oversampled.
        if (_equaliser != null)
        {
            chain.Add(_equaliserUpCaps!);
            chain.Add(_equaliser);
            chain.Add(_equaliserDownResample!);
            chain.Add(_equaliserDownCaps!);
        }

        if (spectrum != null)
        {
            chain.Add(spectrum);
        }

        // After the spectrum, so the VU meter's tap sees the track at its own level and the fader only
        // affects what reaches the sink. Required, not optional: `volume` ships in gst-plugins-base
        // alongside audioconvert/audioresample, so a runtime without it could not build this chain at all.
        _volume = GStreamerNames.Factories.Volume.MakeRequired(GStreamerNames.Elements.Volume);
        chain.Add(_volume);

        // Last of all, and after the spectrum tap: everything upstream — the mix, the equaliser, the meter
        // — works at the rate the file is in, and only what leaves for the device is moved to a pinned rate.
        chain.Add(_outputResample);
        chain.Add(_outputCaps);

        _sinkSource = chain[^1];
        chain.Add(_audioSink);

        foreach (var el in chain)
        {
            _pipeline.Add(el);
        }

        for (var i = 0; i < chain.Count - 1; i++)
        {
            chain[i].Link(chain[i + 1]);
        }

        ApplyOutputRate(_fixedOutputRate);

        _equaliserController.ApplyGains(_equaliser);
        _equaliserController.Register(_equaliser);

        // The equaliser's curve decides half of whether oversampling is worth doing, so a change of curve
        // is a reason to reconsider it. The bus rate decides the other half, and moves on its own path.
        _equaliserController.TopBandsShapedChanged += ReconcileEqualiserOversampling;
        ReconcileEqualiserOversampling();

        _appSrc.NeedData += OnNeedData;

        _bus = _pipeline.Bus ?? throw new InvalidOperationException("Failed to get pipeline bus");
        _bus.AddSignalWatch();
        _bus.Message += OnBusMessage;

        // READY, not PAUSED: PAUSED acquires the audio sink's ring buffer, which anchors its timeline and
        // starts the device clock running. Doing that at construction means the clock accrues all the
        // idle time before the user's first play, so the first buffer (PTS 0) lands that many seconds into
        // the ring buffer — leading silence equal to the launch-to-first-play gap (exposed by the older
        // GStreamer bundled in the Linux AppImage; newer sinks mask it). Staying in READY defers the
        // ring-buffer acquire to the first Play, so its position 0 lines up with when playback starts.
        _pipeline.SetState(GstState.Ready);
    }

    public void Dispose()
    {
        // Atomic check-and-set in a tiny critical section. Setting _isDisposed under _lock — the same lock
        // RecoverPipeline/RebuildPipeline check it under before starting — means no NEW rebuild can begin
        // after this point, because their _isDisposed check and _recovering claim are one atomic step.
        lock (_lock)
        {
            if (_isDisposed)
            {
                return;
            }

            _isDisposed = true;
        }

        // Silence every trigger that could still start a rebuild: the recovery retry timer and the bus
        // error/warning messages. Even a bus Error already mid-dispatch can't start one now — RecoverPipeline
        // re-checks _isDisposed under _lock. The timer is disposed under _lock because ScheduleRecoveryRetry
        // assigns that field under _lock too.
        _bus.Message -= OnBusMessage;
        _bus.RemoveSignalWatch();
        _appSrc.NeedData -= OnNeedData;
        lock (_lock)
        {
            _recoveryRetryTimer?.Dispose();
            _recoveryRetryTimer = null;
        }

        // A rebuild that got past its _isDisposed check just before we set the flag is driving _pipeline
        // through its SetState transitions right now. Wait for it to finish before we tear the pipeline down:
        // two threads mutating/disposing the same native pipeline is a use-after-free. This terminates because
        // RebuildPipeline clears _recovering in its finally and no new rebuild can raise it again (guarded
        // above), and it can't deadlock — RebuildPipeline holds _lock only briefly, never across its SetState.
        var spin = new SpinWait();
        while (true)
        {
            lock (_lock)
            {
                if (!_recovering)
                {
                    break;
                }
            }

            spin.SpinOnce();
        }

        // Now the only thread touching _pipeline, tear it down. SetState(Null) runs outside _lock (holding it
        // across SetState would deadlock against OnNeedData on the streaming thread) and synchronously joins
        // that streaming thread, so no OnNeedData callback outlives this call.
        _equaliserController.TopBandsShapedChanged -= ReconcileEqualiserOversampling;
        _equaliserController.Unregister(_equaliser);

        // gst_element_get_bus() hands back a NEW reference, so the bus taken in the constructor is ours to
        // release — RemoveSignalWatch only detaches the watch. Destroy then frees the pipeline itself; see
        // GstObjectTeardown for why Dispose alone leaves it alive and leaking descriptors.
        _bus.Release();
        _pipeline.Destroy();
    }

    public float Volume
    {
        get
        {
            lock (_lock)
            {
                return _isMuted ? 0f : _volumeLevel;
            }
        }
        set
        {
            var clamped = Math.Clamp(value, 0f, 1f);
            bool muted;
            float level;
            lock (_lock)
            {
                if (_isDisposed)
                {
                    return;
                }

                _isMuted = clamped <= 0f;
                if (!_isMuted)
                {
                    _volumeLevel = clamped;
                }

                muted = _isMuted;
                level = _volumeLevel;
            }

            // Outside the lock: _lock is also taken by OnNeedData on the streaming thread, and the volume
            // element takes its own object lock to apply the property — holding both here would order the
            // two locks against each other.
            _volume[GStreamerNames.Properties.Volume] = (double)level;
            _volume[GStreamerNames.Properties.Mute] = muted;
        }
    }

    // Linear pre-EQ loudness multiplier (1.0 = no change). Written off the playback lane by
    // LoudnessGainCoordinator on each track change and read on the streaming thread in OnNeedData, so it
    // goes through _lock like the volume/mute state. A non-finite or negative value falls back to unity so a
    // bad stored gain can never silence or blow up playback.
    public float LoudnessGain
    {
        get
        {
            lock (_lock)
            {
                return _loudnessGain;
            }
        }
        set
        {
            var safe = float.IsFinite(value) && value >= 0f ? value : 1f;
            lock (_lock)
            {
                _loudnessGain = safe;
            }
        }
    }

    // IPcmBusFormat: what an engine should build its next provider against. A decoder keeps its own rate
    // and the bus follows it, so the rate here only binds a source that has none of its own — a synthesiser.
    // Offering it the pinned rate when there is one means it renders straight into the output rate and the
    // output stage has nothing to do; with nothing pinned it renders at the rate already running, which
    // avoids a reconfigure the moment it starts.
    public PcmFormat Requested
    {
        get
        {
            lock (_lock)
            {
                return PcmFormat.StereoFloat(_fixedOutputRate > 0 ? _fixedOutputRate : _busFormat.SampleRate);
            }
        }
    }

    /// <summary>
    ///     What the device is actually being fed: the pinned rate when the user fixed one, otherwise
    ///     whatever the playing file put on the bus. This — not the bus format — is the honest answer to
    ///     "what is my DAC receiving", and it is what <see cref="OutputFormatChanged" /> reports.
    /// </summary>
    public PcmFormat OutputFormat
    {
        get
        {
            lock (_lock)
            {
                return EffectiveOutputFormat();
            }
        }
    }

    public PcmFormat BusFormat
    {
        get
        {
            lock (_lock)
            {
                return _busFormat;
            }
        }
    }

    public bool EqualiserOversampled
    {
        get
        {
            lock (_lock)
            {
                return _oversampleEqualiser;
            }
        }
    }

    // Raised once the pipeline is actually running at a new format — not when one is requested. Carries
    // nothing: there are two formats worth reporting now and the listener reads whichever it needs, which
    // also stops this firing with one of them stale.
    public event Action? FormatChanged;

    // Apply the user's output settings as one atomic change, mirroring the single event they arrive on.
    //
    // Both land live and take effect on the track already playing. Resampler quality is a plain property
    // set on each resampler. The rate is a capsfilter at the end of the chain, which renegotiates the one
    // stage downstream of it — so pinning a rate, changing it, or letting it go is a caps event and a
    // reconfigure of the output stage, not a rebuild, and the audio does not stop.
    public void ApplyOutputSettings(int fixedOutputRate)
    {
        PcmFormat previousOutput;
        bool rateChanged;
        lock (_lock)
        {
            if (_isDisposed)
            {
                return;
            }

            previousOutput = EffectiveOutputFormat();
            rateChanged = _fixedOutputRate != fixedOutputRate;
            _fixedOutputRate = fixedOutputRate;
        }

        if (!rateChanged)
        {
            return;
        }

        ApplyOutputRate(fixedOutputRate);

        PcmFormat output;
        lock (_lock)
        {
            output = EffectiveOutputFormat();
        }

        if (output != previousOutput)
        {
            FormatChanged?.Invoke();
        }
    }

    /// <summary>
    ///     Open the device exclusively at <paramref name="sampleRate" />, or shared when it is zero.
    ///     Rebuilds, because which element the pipeline ends in is not something a running pipeline can be
    ///     told — unlike the pinned rate, which is a caps change.
    /// </summary>
    public void SetExclusiveOutput(int sampleRate)
    {
        lock (_lock)
        {
            if (_isDisposed || _exclusiveRate == sampleRate)
            {
                return;
            }

            _exclusiveRate = sampleRate;

            // A new request deserves a fresh attempt: the device may have been freed since the last refusal.
            _exclusiveRefused = false;
        }

        if (!_sinkFactory.SupportsExclusive && sampleRate > 0)
        {
            return;
        }

        System.Threading.Tasks.Task.Run(RebuildPipeline);
    }

    // The pin itself. Rate-only caps so the encoding and channel count stay negotiated; ANY hands the
    // output stage nothing to satisfy, which makes its resample a passthrough.
    private void ApplyOutputRate(int fixedOutputRate)
    {
        try
        {
            _outputCaps[GStreamerNames.Properties.Caps] = fixedOutputRate > 0
                ? Caps.FromString(GStreamerNames.RateOnlyCaps(fixedOutputRate))
                : Caps.NewAny();

            _logger.LogInformation(
                fixedOutputRate > 0
                    ? "PCM bridge: output pinned at {Rate} Hz"
                    : "PCM bridge: output follows the source",
                fixedOutputRate);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "PCM bridge: could not pin the output rate to {Rate}", fixedOutputRate);
        }
    }

    // Under _lock. The bus carries the playing file's own rate; the device gets the pinned rate if there is
    // one, and the same thing otherwise.
    private PcmFormat EffectiveOutputFormat()
        => _fixedOutputRate > 0 ? PcmFormat.StereoFloat(_fixedOutputRate) : _busFormat;

    // Turn equaliser oversampling on or off. Applied live: capsfilter accepts a new `caps` while the
    // pipeline is playing and renegotiates upstream, so this takes effect on the next buffer rather than
    // needing the rebuild a chain change would.
    /// <summary>
    ///     Bring the equaliser's oversampling into line with what the chain is currently doing. Called
    ///     whenever either input to that decision moves: the bus rate, and whether the curve touches the
    ///     bands worth correcting.
    /// </summary>
    public void ReconcileEqualiserOversampling()
    {
        PcmFormat busFormat;
        bool wanted;
        lock (_lock)
        {
            if (_isDisposed)
            {
                return;
            }

            busFormat = _busFormat;
            wanted = ShouldOversample(busFormat);
            if (_oversampleEqualiser == wanted)
            {
                return;
            }

            _oversampleEqualiser = wanted;
        }

        ApplyEqualiserOversampling(busFormat, wanted);

        // The strip shows whether the equaliser is oversampled, and nothing else announces it now that it
        // is decided here rather than set.
        FormatChanged?.Invoke();
    }

    // Oversampling is worth its two conversions only when both are true: the equaliser is shaping the bands
    // the bilinear transform warps, and the bus is slow enough for that warping to matter. Either one false
    // and the bracket is a cost with nothing to show for it.
    private bool ShouldOversample(PcmFormat busFormat)
        => _equaliser is not null
           && OversampledRateFor(busFormat, true) is not null
           && _equaliserController.TopBandsAreShaped;

    // The rate the equaliser runs at for a given bus format, or null to leave it at the bus rate.
    //
    // Oversampling exists to move Nyquist away from the top band: equalizer-10bands is a bank of IIR
    // biquads, and the bilinear transform that designs them warps their response as it nears Nyquist, so at
    // 44.1 kHz the 16 kHz band's real curve is not the one the user drew. Above 96 kHz Nyquist is already
    // far enough out that there is nothing left to correct, so doubling there would buy a resample either
    // side of the EQ and no audible change — hence the ceiling rather than an unconditional 2x.
    private static int? OversampledRateFor(PcmFormat busFormat, bool enabled)
        => enabled && busFormat.SampleRate is > 0 and < 96000 ? busFormat.SampleRate * 2 : null;

    private void ApplyEqualiserOversampling(PcmFormat busFormat, bool enabled)
    {
        if (_equaliserUpCaps is null || _equaliserDownCaps is null)
        {
            return;
        }

        var oversampledRate = OversampledRateFor(busFormat, enabled);

        try
        {
            if (oversampledRate is { } rate)
            {
                _equaliserUpCaps[GStreamerNames.Properties.Caps] =
                    Caps.FromString(GStreamerNames.RateOnlyCaps(rate));
                _equaliserDownCaps[GStreamerNames.Properties.Caps] =
                    Caps.FromString(GStreamerNames.RateOnlyCaps(busFormat.SampleRate));
                _logger.LogInformation(
                    "PCM bridge: equaliser oversampling at {Rate} Hz (bus {Bus} Hz)", rate, busFormat.SampleRate);
            }
            else
            {
                // ANY on both filters makes them forward whatever arrives, and the resample between them a
                // passthrough — the chain is shaped for oversampling but does none.
                _equaliserUpCaps[GStreamerNames.Properties.Caps] = Caps.NewAny();
                _equaliserDownCaps[GStreamerNames.Properties.Caps] = Caps.NewAny();
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "PCM bridge: could not apply equaliser oversampling");
        }
    }

    // Set once when each resampler is built and never again: the quality is a constant, so there is no
    // live change to apply.
    private void ApplyResamplerQuality(Element resample)
    {
        try
        {
            resample[GStreamerNames.Properties.Quality] = AudioOutputSettings.ResamplerQuality;
        }
        catch (Exception ex)
        {
            // A build of audioresample without the property would throw; the pipeline is still perfectly
            // usable at its default quality, so log and carry on rather than failing playback over it.
            _logger.LogWarning(ex, "PCM bridge: could not set resampler quality to {Quality}",
                AudioOutputSettings.ResamplerQuality);
        }
    }

    public void SetFactors(float primary, float fade)
    {
        lock (_lock)
        {
            _primaryFactor = primary;
            _fadeFactor = fade;
        }
    }

    public void PromoteFade()
    {
        lock (_lock)
        {
            _primaryProvider = _fadeProvider;
            _fadeProvider = null;
            _primaryFactor = 1f;
            _fadeFactor = 0f;
            _primaryLeftover = [];
            _fadeLeftover = [];
        }
    }

    // Route output to a specific PipeWire/PulseAudio sink (null restores the platform default sink via
    // autoaudiosink — the desktop path). A stream born targeting an explicit device negotiates where the
    // default-routing path won't (e.g. a no-ELD HDMI sink pipewire considers unavailable).
    public void SetOutputDevice(string? deviceName)
    {
        var normalised = deviceName.NullIfBlank();
        lock (_lock)
        {
            if (_isDisposed || normalised == _outputDevice)
            {
                return;
            }

            _outputDevice = normalised;
        }

        _logger.LogInformation("PCM bridge: routing audio output to {Device}", normalised ?? "default");
        RebuildPipeline();
    }

    // The platform's default output device has changed underneath a sink that resolved one when it opened
    // and never asks again. Rebuilding is the only way to make it ask: the sink element is created from
    // scratch, which is where every backend re-reads what "default" means now.
    //
    // An explicitly named device is left alone. Something asked for that device by name — the kiosk routing
    // a stream at a chosen sink — and following the system default instead would be overriding it.
    public void ReopenOutputDevice()
    {
        lock (_lock)
        {
            if (_isDisposed || _outputDevice is not null)
            {
                return;
            }
        }

        _logger.LogInformation("PCM bridge: the default output device changed — re-opening the sink");

        // Dispatched, like SetExclusiveOutput and for the same reason: the caller is a bus lane, and a
        // rebuild holds it for as long as SetState takes to tear the pipeline down and bring it back.
        System.Threading.Tasks.Task.Run(RebuildPipeline);
    }

    public void SetPrimary(IPcmSampleProvider? provider)
    {
        lock (_lock)
        {
            _primaryProvider = provider;
            _primaryLeftover = [];
            if (provider != null)
            {
                _discont.Set();
            }
        }
    }

    public void SetFade(IPcmSampleProvider? provider)
    {
        lock (_lock)
        {
            _fadeProvider = provider;
            _fadeLeftover = [];
            if (provider != null)
            {
                _discont.Set();
            }
        }
    }

    public void ClearFade()
    {
        lock (_lock)
        {
            _fadeProvider = null;
            _fadeFactor = 0f;
            _fadeLeftover = [];
        }
    }

    public void Play()
    {
        lock (_lock)
        {
            _targetState = GstState.Playing;
        }

        _pipeline.SetState(GstState.Playing);
    }

    public void Pause()
    {
        lock (_lock)
        {
            _targetState = GstState.Paused;
        }

        _pipeline.SetState(GstState.Paused);
    }

    // Discards audio already rendered into the sink's ring buffer so the next thing to play doesn't begin
    // with a stale tail — on Stop (a resume would otherwise blip) and on a hard Load swap (the new track
    // would otherwise start under the old track's leftover tail). The timeline resets to zero alongside our
    // sample counter (mirroring the recovery path) so the next buffer's PTS lines up with the post-flush
    // running time. Never called from Pause(): a user pause must keep its buffer so resume is seamless.
    public void Flush()
    {
        _pipeline.SendEvent(Event.NewFlushStart());
        _pipeline.SendEvent(Event.NewFlushStop(true));
        lock (_lock)
        {
            Interlocked.Exchange(ref _samplesWritten, 0);
            _discont.Set();
            _primaryLeftover = [];
            _fadeLeftover = [];
        }
    }

    public void PrepareSeek()
    {
        _seekPending = true;
    }

    public void NotifySeek()
    {
        _discont.Set();
        _seekPending = false;
    }

    public event EventHandler? EndOfStreamReached;

    private void OnNeedData(object? sender, NeedDataArgs e)
    {
        IPcmSampleProvider? primary, fade;
        float primaryFactor, fadeFactor, loudnessGain;
        byte[] primaryLeftover, fadeLeftover;
        PcmFormat busFormat;
        lock (_lock)
        {
            primary = _primaryProvider;
            fade = _fadeProvider;
            primaryFactor = _primaryFactor;
            fadeFactor = _fadeFactor;
            loudnessGain = _loudnessGain;
            primaryLeftover = _primaryLeftover;
            fadeLeftover = _fadeLeftover;
            busFormat = _busFormat;
        }

        var isDiscont = _discont.Consume();

        if (primary is null && fade is null)
        {
            WarnOnFlow(PushSilence(isDiscont, busFormat));
            return;
        }

        // A provider whose format does not match the bus cannot have its bytes pushed: they would be
        // reinterpreted at the wrong rate and stride, which is a burst of noise at the wrong pitch. Ask for
        // a reconfigure and hold the timeline open with silence until the pipeline is running at its rate.
        // Silence rather than nothing: appsrc starved of data stalls the sink instead of waiting.
        if (!TryAlignBusFormat(primary, fade, busFormat))
        {
            // Re-read: a live switch has already re-stated appsrc's caps, so the gap-filling silence has to
            // be written in the format the pipeline is now expecting rather than the one captured above.
            lock (_lock)
            {
                busFormat = _busFormat;
            }

            WarnOnFlow(PushSilence(isDiscont, busFormat));
            return;
        }

        var (primaryData, primaryEnded) = primary?.FillBuffer() ?? ([], false);

        // Only pull the fade stream once it actually contributes to the mix. A prerolled next track
        // sits in the fade slot at factor 0 until a crossfade ramps it in (or a gapless swap promotes
        // it to primary via PromoteFade). Draining it here would advance — and for a self-rendering
        // provider like the retro engine, silently exhaust to EOS — the stream before it ever plays,
        // firing a spurious EndReached that triggers a premature swap to an already-ended provider.
        byte[] output;
        if (fade is null || fadeFactor <= 0f)
        {
            output = primaryData;
        }
        else if (primary is null || primaryFactor <= 0f)
        {
            var (fadeData, _) = fade.FillBuffer();
            output = fadeData;
        }
        else
        {
            var (fadeData, _) = fade.FillBuffer();

            // Both streams contribute to this block, but they arrive at different granularities — a
            // decoder hands over large buffers while the retro synth emits one small tick per call.
            // Coalesce the finer side up to the coarser side's length (caching any surplus) so each
            // callback consumes the same number of samples from both. Without this the fine side is
            // under-pulled: its audio stutters and its byte-derived position lags the real timeline.
            var blockBytes = Math.Max(primaryData.Length, fadeData.Length);
            var fadeEnded = false;
            primaryData = PcmMix.FitToBlock(primary, primaryData, ref primaryEnded, ref primaryLeftover, blockBytes);
            fadeData = PcmMix.FitToBlock(fade, fadeData, ref fadeEnded, ref fadeLeftover, blockBytes);
            output = PcmMix.MixF32Le(primaryData, primaryFactor, fadeData, fadeFactor);

            lock (_lock)
            {
                if (_primaryProvider == primary)
                {
                    _primaryLeftover = primaryLeftover;
                }

                if (_fadeProvider == fade)
                {
                    _fadeLeftover = fadeLeftover;
                }
            }
        }

        if (output.Length > 0)
        {
            var samples = output.Length / busFormat.BytesPerFrame;
            // Per-track loudness normalisation only — it runs before the EQ element downstream, which is
            // what makes it the pre-EQ gain stage. The user's fader is NOT applied here: it is the _volume
            // element at the end of the chain, past the spectrum tap the VU meter reads.
            PcmMix.ApplyGain(output, loudnessGain);
            WarnOnFlow(StampAndPush(output, samples, isDiscont, busFormat));
        }
        else if (!primaryEnded)
        {
            WarnOnFlow(PushSilence(isDiscont, busFormat));
        }

        if (primaryEnded && !_seekPending)
        {
            lock (_lock)
            {
                if (_primaryProvider == primary)
                {
                    _primaryProvider = null;
                }
            }

            EndOfStreamReached?.Invoke(this, EventArgs.Empty);
        }
    }

    // A 20 ms block of silence in the current bus format, pushed to keep the timeline advancing when no
    // provider has audio ready — including while a follow-source reconfigure is pending, where the primary
    // provider is producing at a rate the pipeline is not yet running at.
    // Whether the providers currently feeding the bus are producing the format it is running at. Called on
    // the streaming thread once per callback, so the common case — everything already aligned — is a struct
    // comparison and nothing else.
    private bool TryAlignBusFormat(IPcmSampleProvider? primary, IPcmSampleProvider? fade, PcmFormat busFormat)
    {
        // The primary owns the bus; the fade slot only gets a say when nothing is playing on the primary
        // (a preloaded next track promoted into an empty bus). A crossfade between two different formats is
        // resolved before it starts — the engine declines the fade — so the two can't disagree here.
        var required = (primary ?? fade)?.Format ?? busFormat;

        // Not prerolled: the decoder has not negotiated a rate yet, so it has no bytes to hand over either.
        // Letting the callback through costs nothing (FillBuffer returns empty and the silence path runs)
        // and avoids reconfiguring the pipeline to a format that is about to be replaced by the real one.
        if (!required.IsValid || required == busFormat)
        {
            return true;
        }

        AdoptBusFormat(required);
        return false;
    }

    // Move the bus to a new format. How that is done turns on whether the output is pinned, and the
    // difference is the whole value of pinning one: with a pin, nothing downstream of the output capsfilter
    // changes when the source rate does, so the head of the chain is re-stated live and the device is never
    // re-opened. Without one the sink itself has to move, which needs the rebuild.
    //
    // Safe to call repeatedly — a format already pending or already running is dropped — and safe to call
    // from the streaming thread, which is why the rebuild is dispatched rather than run inline:
    // RebuildPipeline's SetState(Null) joins that very thread.
    private void AdoptBusFormat(PcmFormat format)
    {
        bool pinned;
        lock (_lock)
        {
            if (_isDisposed || _pendingBusFormat == format || _busFormat == format)
            {
                return;
            }

            pinned = _fixedOutputRate > 0;
            if (!pinned)
            {
                _pendingBusFormat = format;
            }
        }

        if (pinned)
        {
            SwitchBusFormatLive(format);
            return;
        }

        _logger.LogInformation("PCM bridge: switching output bus to {Format}", format);
        System.Threading.Tasks.Task.Run(RebuildPipeline);
    }

    // Re-state appsrc's caps without stopping anything. Runs on the streaming thread, between two pushes,
    // so the new caps are in place before the next buffer is stamped in the new rate.
    private void SwitchBusFormatLive(PcmFormat format)
    {
        lock (_lock)
        {
            if (_isDisposed || _busFormat == format)
            {
                return;
            }

            var previous = _busFormat;
            _busFormat = format;
            _pendingBusFormat = null;

            // Carry-over blocks were measured in the outgoing format's stride; keeping them would splice
            // bytes of one width into a block of another.
            _primaryLeftover = [];
            _fadeLeftover = [];

            // PTS is a sample count divided by the rate, so the count cannot cross a rate change. Bank the
            // time already pushed and restart the count, and the timeline stays monotonic across the switch.
            Interlocked.Add(ref _timeBaseNs, (long)SamplesToNs(Interlocked.Exchange(ref _samplesWritten, 0), previous));
        }

        // Guarded because this runs as a native appsrc callback: an exception unwinding from here goes into
        // a GStreamer frame, which is an abort rather than a caught error. The state above is already
        // updated, so a failed re-caps leaves the next callback pushing the new format into a pipeline still
        // negotiated for the old one — audible, recoverable, and logged, which beats killing the process.
        try
        {
            _appSrc.Caps = Caps.FromString(GStreamerNames.RawPcmCaps(format));
            _discont.Set();
            _logger.LogInformation("PCM bridge: bus now {Format}, output stays pinned", format);

            // The output has not moved — that is the point of pinning — but the pipeline is processing a new
            // rate, and a readout told only about the output would never learn the track had changed.
            FormatChanged?.Invoke();
            ReconcileEqualiserOversampling();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "PCM bridge: could not re-state appsrc caps for {Format}", format);
        }
    }

    private FlowReturn PushSilence(bool isDiscont, PcmFormat busFormat)
    {
        var silenceFrames = busFormat.SampleRate / 50;
        return StampAndPush(new byte[silenceFrames * busFormat.BytesPerFrame], silenceFrames, isDiscont, busFormat);
    }

    // Wrap a PCM block in a buffer stamped with the running PTS, advance the sample counter, and push it to
    // appsrc. The Pts read and the Add must bracket every push from both the data and silence paths so the
    // timeline never skips or repeats — keeping that in one place is the point of this method.
    private FlowReturn StampAndPush(byte[] data, int samples, bool isDiscont, PcmFormat busFormat)
    {
        using var buffer = new Buffer(data);
        buffer.Pts = (ulong)Interlocked.Read(ref _timeBaseNs)
                     + SamplesToNs(Interlocked.Read(ref _samplesWritten), busFormat);
        buffer.Duration = SamplesToNs(samples, busFormat);
        if (isDiscont)
        {
            buffer.SetFlags(BufferFlags.Discont);
        }

        Interlocked.Add(ref _samplesWritten, samples);
        return _appSrc.PushBuffer(buffer);
    }

    private static ulong SamplesToNs(long samples, PcmFormat busFormat)
        => (ulong)(samples * 1_000_000_000L / busFormat.SampleRate);

    // A non-OK flow return from appsrc is a genuine runtime problem (downstream wedged, EOS, etc.)
    // worth surfacing in Release as well, so this stays unconditional.
    private void WarnOnFlow(FlowReturn flow)
    {
        if (flow != FlowReturn.Ok)
        {
            _logger.LogWarning("PCM bridge: appsrc PushBuffer returned {Flow}", flow);
        }
    }

    // Runs on the GLib loop thread as a native→managed signal callback. It must NEVER throw: an
    // exception unwinding into the native GLib frame can tear down the shared MainLoop, silently
    // killing all bus dispatch (spectrum/VU levels, pipeline errors) for the rest of the session.
    private void OnBusMessage(object sender, MessageArgs e)
    {
        try
        {
            switch (e.Message.Type)
            {
                case MessageType.Error:
                    e.Message.ParseError(out _, out var errDebug);
                    _logger.LogError("PCM bridge pipeline error: {Debug}", errDebug ?? string.Empty);
                    RecoverPipeline();
                    return;

                case MessageType.Warning:
                    e.Message.ParseWarning(out _, out var warnDebug);
                    _logger.LogWarning("PCM bridge pipeline warning: {Debug}", warnDebug ?? string.Empty);
                    return;

                case MessageType.Eos:
                    _logger.LogWarning("PCM bridge pipeline received unexpected EOS");
                    return;

                case MessageType.Element:
                    var structure = e.Message.Structure;
                    if (structure?.Name == "spectrum")
                    {
                        var structStr = structure.ToString() ?? string.Empty;
                        if (structStr.Length > 0)
                        {
                            _spectrumProcessor.Process(structStr);
                        }
                    }

                    return;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "PCM bridge: bus message handler threw ({Type}) — swallowed to keep the GLib loop alive",
                e.Message.Type);
        }
    }

    // The shared output pipeline halts dataflow once an element posts an ERROR, and would stay silent
    // for every plugin until the app restarts. Reset it so the next provider's audio flows again. A
    // burst of errors is throttled to one reset per window, but rather than giving up after the throttle
    // we schedule a retry — so a sink that's momentarily bad at startup (or until the user picks a
    // working output) self-heals instead of wedging audio for the whole session.
    private void RecoverPipeline()
    {
        lock (_lock)
        {
            if (_isDisposed || _recovering)
            {
                return;
            }

            var sinceLast = DateTime.UtcNow - _lastRecoveryAttempt;
            if (sinceLast < RecoveryThrottle)
            {
                ScheduleRecoveryRetry(RecoveryThrottle - sinceLast);
                return;
            }

            _lastRecoveryAttempt = DateTime.UtcNow;
        }

        _logger.LogWarning("PCM bridge: resetting pipeline to recover (target state {Target})", _targetState);
        RebuildPipeline();
    }

    private void ScheduleRecoveryRetry(TimeSpan delay)
    {
        if (_retryPending)
        {
            return;
        }

        _retryPending = true;
        _recoveryRetryTimer?.Dispose();
        _recoveryRetryTimer = new Timer(_ =>
        {
            lock (_lock)
            {
                _retryPending = false;
            }

            RecoverPipeline();
        }, null, delay + TimeSpan.FromMilliseconds(50), Timeout.InfiniteTimeSpan);
    }

    // Reset the pipeline to NULL and back to the last requested state, rebuilding the audio sink from the
    // current output device and re-stating the appsrc caps from the current bus format. PTS restarts at
    // zero because the NULL→PLAYING cycle starts a fresh segment. The loop re-applies any output device or
    // bus format that changed mid-rebuild, so neither a switch nor a format change can be lost to a
    // concurrent recovery. _recovering (not _lock) guards the SetState calls — holding _lock across them
    // would deadlock against OnNeedData on the streaming thread.
    private void RebuildPipeline()
    {
        lock (_lock)
        {
            if (_isDisposed || _recovering)
            {
                return;
            }

            _recovering = true;
        }

        try
        {
            while (true)
            {
                string? device;
                GstState target;
                PcmFormat format;
                int exclusiveRate;
                lock (_lock)
                {
                    device = _outputDevice;
                    target = _targetState;
                    format = _pendingBusFormat ?? _busFormat;

                    // A device that refused exclusive use once is not asked again until the request
                    // changes, so a busy device costs one failed open rather than one per rebuild.
                    exclusiveRate = _exclusiveRefused ? 0 : _exclusiveRate;
                }

                _pipeline.SetState(GstState.Null);

                // Caps are re-stated while the pipeline is in NULL: appsrc renegotiates downstream on the
                // way back up, so audioconvert/audioresample re-resolve against the sink for the new format.
                _appSrc.Caps = Caps.FromString(GStreamerNames.RawPcmCaps(format));

                _sinkSource.Unlink(_audioSink);
                _pipeline.Remove(_audioSink);
                _audioSink = _sinkFactory.Create(device, exclusiveRate);
                _pipeline.Add(_audioSink);
                _sinkSource.Link(_audioSink);
                Interlocked.Exchange(ref _samplesWritten, 0);
                Interlocked.Exchange(ref _timeBaseNs, 0);
                _discont.Set();

                // Exclusive use is refused whenever something else holds the device, which is ordinary
                // rather than exceptional. Reopening shared keeps music playing — the readout then shows
                // the system converting, which is the truth — where failing hard would just be silence.
                if (_pipeline.SetState(target) == StateChangeReturn.Failure && exclusiveRate > 0)
                {
                    _logger.LogWarning(
                        "PCM bridge: the device would not open exclusively at {Rate} Hz — something else is "
                        + "using it. Falling back to shared output.", exclusiveRate);

                    lock (_lock)
                    {
                        _exclusiveRefused = true;
                    }

                    continue;
                }

                bool formatChanged;
                bool settled;
                lock (_lock)
                {
                    // Carry-over blocks were measured in the outgoing format's stride; keeping them would
                    // splice bytes of one width into a block of another.
                    formatChanged = format != _busFormat;
                    if (formatChanged)
                    {
                        _primaryLeftover = [];
                        _fadeLeftover = [];
                    }

                    _busFormat = format;
                    if (_pendingBusFormat == format)
                    {
                        _pendingBusFormat = null;
                    }

                    settled = device == _outputDevice && _pendingBusFormat is null;
                }

                // Outside the lock: a handler is free to call back into the bridge, and doing so while
                // holding _lock would deadlock against the streaming thread.
                if (formatChanged)
                {
                    // The oversampled rate is derived from the bus rate, and so is whether to oversample at
                    // all — a bus that has moved past 96 kHz has nothing left to correct.
                    ReconcileEqualiserOversampling();

                    FormatChanged?.Invoke();
                }

                if (settled)
                {
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "PCM bridge: pipeline rebuild failed");
        }
        finally
        {
            lock (_lock)
            {
                _recovering = false;
            }
        }
    }

    private static Element? TryBuildSpectrum()
    {
        try
        {
            var spectrum = GStreamerNames.Factories.Spectrum.MakeOptional(null);
            if (spectrum == null)
            {
                return null;
            }

            spectrum[GStreamerNames.Properties.Bands] = (uint)10;
            spectrum[GStreamerNames.Properties.Threshold] = -80;
            spectrum[GStreamerNames.Properties.PostMessages] = true;
            // ~30 Hz. Each message is parsed and published, and every one of them lands on the UI thread;
            // at the previous 16 ms the meter received two messages per displayed frame and could only ever
            // draw the newer, so half of that work was invisible by construction.
            spectrum[GStreamerNames.Properties.Interval] = (ulong)33_000_000;
            spectrum[GStreamerNames.Properties.MessageMagnitude] = true;
            spectrum[GStreamerNames.Properties.MessagePhase] = false;
            try
            {
                spectrum[GStreamerNames.Properties.FrequencyScale] = (uint)1;
            }
            catch
            {
                /* older GStreamer */
            }

            return spectrum;
        }
        catch
        {
            return null;
        }
    }
}