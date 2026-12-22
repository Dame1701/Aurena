// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio.Pcm;
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.MessageBus;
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
    private readonly BusMessageWatch _busWatch;
    private readonly GStreamerEqualiserController _equaliserController;
    private readonly Lock _lock = new();
    private readonly ILogger<GStreamerPcmBridge> _logger;
    private readonly Pipeline _pipeline;

    // The VU meter's tap. Not an element in the chain: it observes a pad, so it reads every format the
    // bus can carry and adds nothing to anyone's pipeline. See VuAnalysisProbe.
    private readonly VuAnalysisProbe _vuProbe;

    // Builds the last element in the chain. The one place the platforms differ: macOS keeps an ordinary
    // sink and writes the device's rate, while Windows and Linux reach a rate by opening the device
    // exclusively, which is a different element entirely.
    private readonly IAudioSinkFactory _sinkFactory;

    // Whether this GStreamer build has the optional filter at all, settled once at construction: a plan
    // cannot ask for an element the registry has not got, and asking costs a creation either way.
    private readonly bool _hasEqualiser;

    // The filters currently linked between the appsrc and the sink, keyed by the stage each one plays.
    // Which stages are present follows the mode rather than being fixed: bit-perfect output links none of
    // them, because an element left in a chain is bypassed only for as long as the caps happen to suit it
    // — see PcmChainPlan.
    //
    // Membership changes only during a rebuild, with the pipeline in NULL. An element that leaves is
    // removed from the bin and forgotten, never kept for re-use: gst_bin_remove drops the bin's reference,
    // and a wrapper still pointing at what that may have freed is a use-after-free. It is the same rule the
    // sink has always been swapped by, and the alternative is reference arithmetic against a wrapper that
    // does not document how many references it holds.
    //
    // The cost is one element left unreclaimed per change of membership, which is a change of mode — rare
    // and deliberate. (It used to be worse: while the VU meter was an element whose membership followed
    // the sample width, a library alternating 16-bit and 24-bit tracks left one behind per crossing. The
    // meter is a pad probe now, and nothing joins or leaves for it.) A bare element holds no bus and so
    // no file descriptors — this is not the leak GstObjectTeardown exists for — but it is unbounded
    // across a long session, and worth revisiting with a measured reference count rather than the assumed
    // one that would be needed to reclaim it here.
    private readonly Dictionary<PcmStage, Element> _stages = [];
    private IReadOnlyList<PcmStage> _linkedStages = [];

    // What the sink is linked to: the last filter in the chain, or the appsrc itself when the chain is
    // empty. Re-pointed by RelinkChain and read by every sink swap.
    private Element _sinkSource;
    private Element _audioSink;

    // Whether the output is bit-perfect: the file's own format end to end, and nothing in the chain that
    // could alter a sample. Read on the streaming thread as well as written from the control thread, so it
    // goes through _lock with the rest of the control state.
    private bool _bitPerfect;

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
        bool bitPerfect,
        IAudioSinkFactory sinkFactory,
        GStreamerEqualiserController equaliserController,
        IMemoryMessageBus messageBus,
        ILogger<GStreamerPcmBridge> logger)
    {
        _busFormat = busFormat;
        _fixedOutputRate = fixedOutputRate;
        _bitPerfect = bitPerfect;
        _sinkFactory = sinkFactory;
        _equaliserController = equaliserController;
        _logger = logger;
        _vuProbe = new VuAnalysisProbe(messageBus, logger);

        _appSrc = new AppSrc(GStreamerNames.Elements.Source);
        _appSrc.Caps = Caps.FromString(GStreamerNames.RawPcmCaps(busFormat));
        _appSrc.Format = Format.Time;

        _hasEqualiser = HasFactory(GStreamerNames.Factories.Equaliser10Bands);

        _audioSink = _sinkFactory.Create(_outputDevice, _exclusiveRate);
        _pipeline = new Pipeline(GStreamerNames.Elements.Pipeline);

        // The shortest pipeline there is — which is also exactly what bit-perfect output runs. RelinkChain
        // inserts the filters the mode asks for between the two, so the empty chain is the starting point
        // rather than a special case.
        _sinkSource = _appSrc;
        _pipeline.Add(_appSrc);
        _pipeline.Add(_audioSink);
        _appSrc.Link(_audioSink);

        RelinkChain(_bitPerfect);

        // The equaliser's curve decides half of whether oversampling is worth doing, so a change of curve
        // is a reason to reconsider it. The bus rate decides the other half, and moves on its own path.
        _equaliserController.TopBandsShapedChanged += ReconcileEqualiserOversampling;
        ReconcileEqualiserOversampling();

        _appSrc.NeedData += OnNeedData;

        _bus = _pipeline.Bus ?? throw new InvalidOperationException("Failed to get pipeline bus");
        _busWatch = new BusMessageWatch(_bus, OnBusMessage);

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
        _busWatch.Dispose();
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
        // Only then is it safe to remove the need-data handler: see BusMessageWatch for what removing a GLib
        // signal handler while another thread is emitting it does.
        _pipeline.SetState(GstState.Null);
        _appSrc.NeedData -= OnNeedData;

        _equaliserController.TopBandsShapedChanged -= ReconcileEqualiserOversampling;
        _equaliserController.Unregister(Stage(PcmStage.Equaliser));

        // Before the pipeline is destroyed: a probe outliving the pad it is on points at freed memory.
        _vuProbe.Detach();

        // gst_element_get_bus() hands back a NEW reference, so the bus taken in the constructor is ours to
        // release; removing the watch does not release it. Destroy then frees the pipeline itself; see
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
            ApplyVolume(level, muted);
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
    ///     Whether the device is open exclusively right now: one was asked for, and the open that followed
    ///     was not refused. Read by the coordinator, which turns it into what the strip reports.
    /// </summary>
    public bool ExclusiveOutputHeld
    {
        get
        {
            lock (_lock)
            {
                return _exclusiveRate > 0 && !_exclusiveRefused;
            }
        }
    }

    // IPcmBusFormat: bit-perfect is the one mode where the shape above is only a suggestion. There is no
    // chain to convert anything, so whatever the decoder hands over is what the bus runs at.
    public bool AcceptsSourceFormat
    {
        get
        {
            lock (_lock)
            {
                return _bitPerfect;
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
    public void ApplyOutputSettings(int fixedOutputRate, bool bitPerfect)
    {
        PcmFormat previousOutput;
        bool rateChanged;
        bool modeChanged;
        lock (_lock)
        {
            if (_isDisposed)
            {
                return;
            }

            previousOutput = EffectiveOutputFormat();
            rateChanged = _fixedOutputRate != fixedOutputRate;
            modeChanged = _bitPerfect != bitPerfect;
            _fixedOutputRate = fixedOutputRate;
            _bitPerfect = bitPerfect;
        }

        if (!rateChanged && !modeChanged)
        {
            return;
        }

        // A change of mode is a change of which elements the pipeline contains, and that is not something a
        // running pipeline can be told — so it goes the way an exclusive open does, through a rebuild. The
        // pinned rate is only a caps event, and the audio survives it; the rebuild re-applies it either way.
        if (modeChanged)
        {
            System.Threading.Tasks.Task.Run(RebuildPipeline);
        }
        else
        {
            ApplyOutputRate(fixedOutputRate);
        }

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
        // Bit-perfect output has no output stage to pin — the rate it runs at is the file's, and the
        // absence of the capsfilter is what guarantees nothing converts into anything else.
        if (Stage(PcmStage.OutputCaps) is not { } outputCaps)
        {
            return;
        }

        try
        {
            outputCaps[GStreamerNames.Properties.Caps] = fixedOutputRate > 0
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
        => Stage(PcmStage.Equaliser) is not null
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
        if (Stage(PcmStage.EqualiserUpCaps) is not { } equaliserUpCaps
            || Stage(PcmStage.EqualiserDownCaps) is not { } equaliserDownCaps)
        {
            return;
        }

        var oversampledRate = OversampledRateFor(busFormat, enabled);

        try
        {
            if (oversampledRate is { } rate)
            {
                equaliserUpCaps[GStreamerNames.Properties.Caps] =
                    Caps.FromString(GStreamerNames.RateOnlyCaps(rate));
                equaliserDownCaps[GStreamerNames.Properties.Caps] =
                    Caps.FromString(GStreamerNames.RateOnlyCaps(busFormat.SampleRate));
                _logger.LogInformation(
                    "PCM bridge: equaliser oversampling at {Rate} Hz (bus {Bus} Hz)", rate, busFormat.SampleRate);
            }
            else
            {
                // ANY on both filters makes them forward whatever arrives, and the resample between them a
                // passthrough — the chain is shaped for oversampling but does none.
                equaliserUpCaps[GStreamerNames.Properties.Caps] = Caps.NewAny();
                equaliserDownCaps[GStreamerNames.Properties.Caps] = Caps.NewAny();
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
        bool bitPerfect;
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
            bitPerfect = _bitPerfect;
        }

        // Bit-perfect pushes the decoder's bytes through untouched, so the two things this method does to
        // them are declined rather than applied: a crossfade would sum two streams, and the loudness gain
        // would scale one. The fade slot itself is left alone — it is how a gapless next track is promoted,
        // which moves bytes rather than changing them — it is simply never mixed in.
        if (bitPerfect)
        {
            loudnessGain = 1f;
            if (primary is not null)
            {
                fade = null;
                primaryFactor = 1f;
            }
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

    // Runs on the GLib loop thread as a native→managed bus watch callback. It must NEVER throw: an
    // exception unwinding into the native GLib frame can tear down the shared MainLoop, silently
    // killing all bus dispatch (pipeline errors and recovery) for the rest of the session.
    private void OnBusMessage(Message message)
    {
        try
        {
            switch (message.Type)
            {
                case MessageType.Error:
                    message.ParseError(out _, out var errDebug);
                    _logger.LogError("PCM bridge pipeline error: {Debug}", errDebug ?? string.Empty);
                    RecoverPipeline();
                    return;

                case MessageType.Warning:
                    message.ParseWarning(out _, out var warnDebug);
                    _logger.LogWarning("PCM bridge pipeline warning: {Debug}", warnDebug ?? string.Empty);
                    return;

                case MessageType.Eos:
                    _logger.LogWarning("PCM bridge pipeline received unexpected EOS");
                    return;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "PCM bridge: bus message handler threw ({Type}) — swallowed to keep the GLib loop alive",
                message.Type);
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
                bool bitPerfect;
                lock (_lock)
                {
                    device = _outputDevice;
                    target = _targetState;
                    format = _pendingBusFormat ?? _busFormat;
                    bitPerfect = _bitPerfect;

                    // A device that refused exclusive use once is not asked again until the request
                    // changes, so a busy device costs one failed open rather than one per rebuild.
                    exclusiveRate = _exclusiveRefused ? 0 : _exclusiveRate;
                }

                _pipeline.SetState(GstState.Null);

                // Caps are re-stated while the pipeline is in NULL: appsrc renegotiates downstream on the
                // way back up, so audioconvert/audioresample re-resolve against the sink for the new format.
                _appSrc.Caps = Caps.FromString(GStreamerNames.RawPcmCaps(format));

                // Before the sink is swapped, so the swap below re-links whatever the chain now ends in.
                RelinkChain(bitPerfect);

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

    /// <summary>The element currently playing <paramref name="stage" />, or null when the chain has none.</summary>
    private Element? Stage(PcmStage stage) => _stages.GetValueOrDefault(stage);

    // Whether the registry can make this element, asked by making one and letting it go. The probe is
    // never parented, so the reference it arrives with is ours to drop — see GstObjectTeardown.
    private static bool HasFactory(string factoryName)
    {
        var probe = factoryName.MakeOptional(null);
        if (probe is null)
        {
            return false;
        }

        probe.Release();
        return true;
    }

    /// <summary>
    ///     Bring the linked chain into line with the plan for the mode the output is in.
    ///     <para>
    ///         Only ever called with the pipeline in NULL — from the constructor, and from
    ///         <see cref="RebuildPipeline" /> — because bin membership and linking are not things a running
    ///         pipeline tolerates. A plan that matches what is already linked leaves the elements alone,
    ///         which is every call but the one that follows a change of mode; the VU tap is re-placed
    ///         either way, because every rebuild is a fresh stream for it to read.
    ///     </para>
    /// </summary>
    private void RelinkChain(bool bitPerfect)
    {
        var wanted = PcmChainPlan.Between(bitPerfect, _hasEqualiser);
        if (!wanted.SequenceEqual(_linkedStages))
        {
            // The tap comes off before anything moves: a probe on a pad whose element is about to leave the
            // bin is a probe on freed memory.
            _vuProbe.Detach();

            // The whole run comes apart next: nothing may still be linked to an element about to leave it.
            UnlinkRun(_linkedStages);

            foreach (var stage in _linkedStages.Where(stage => !wanted.Contains(stage)))
            {
                var leaving = _stages[stage];
                if (stage == PcmStage.Equaliser)
                {
                    _equaliserController.Unregister(leaving);
                }

                _pipeline.Remove(leaving);
                _stages.Remove(stage);
            }

            foreach (var stage in wanted.Where(stage => !_stages.ContainsKey(stage)))
            {
                var joining = CreateStage(stage);
                _stages[stage] = joining;
                _pipeline.Add(joining);
            }

            _linkedStages = wanted;
            LinkRun(wanted);
            ApplyStageSettings();

            _logger.LogInformation("PCM bridge: chain is {Chain}",
                wanted.Count == 0 ? "src → sink (bit-perfect)" : $"src → {string.Join(" → ", wanted)} → sink");
        }

        // Outside the membership check, so the tap is (re)placed on every rebuild rather than only on the
        // ones that changed what the chain contains — a rebuild the plan did not move is still a new
        // stream for the analyser to read from the start.
        _vuProbe.Attach(AnalysisPad(wanted));
    }

    /// <summary>
    ///     Where the VU meter reads from: <b>the last pad before the volume element, or the appsrc's src
    ///     pad when the chain has no volume element.</b>
    ///     <para>
    ///         One positional rule rather than one per mode. In the ordinary chain that pad is downstream
    ///         of the equaliser and upstream of the fader, so the bars follow the EQ curve (a curve you can
    ///         see working is easier to trust than one you can only hear) and ignore the volume slider
    ///         (pre-fader metering: the meter describes the signal, not the monitoring level, and the bars
    ///         keep moving while muted). In a bit-perfect chain there is no equaliser and no fader, so that
    ///         pad <i>is</i> the appsrc's and the bars show the file as it goes to the DAC. The reading
    ///         differs because the chain differs, not because the rule did.
    ///     </para>
    /// </summary>
    private Pad AnalysisPad(IReadOnlyList<PcmStage> stages)
    {
        // A fader at position 0, or no fader at all, both leave the appsrc as the thing in front of it.
        var fader = stages.ToList().IndexOf(PcmStage.Volume);
        var upstream = fader > 0 ? _stages[stages[fader - 1]] : _appSrc;
        return upstream.GetStaticPad("src");
    }

    private void UnlinkRun(IReadOnlyList<PcmStage> stages) => WalkRun(stages, (a, b) => a.Unlink(b));

    private void LinkRun(IReadOnlyList<PcmStage> stages)
    {
        WalkRun(stages, (a, b) => a.Link(b));
        _sinkSource = stages.Count == 0 ? _appSrc : _stages[stages[^1]];
    }

    // The run is always appsrc, then the stages in order, then the sink — so linking it and taking it apart
    // are the same walk with a different verb, and neither can drift from the other.
    private void WalkRun(IReadOnlyList<PcmStage> stages, Action<Element, Element> join)
    {
        var run = new List<Element> { _appSrc };
        run.AddRange(stages.Select(stage => _stages[stage]));
        run.Add(_audioSink);

        for (var i = 0; i < run.Count - 1; i++)
        {
            join(run[i], run[i + 1]);
        }
    }

    // Each stage knows how to make itself, so joining the chain is one call rather than a block of
    // construction per site. Everything a stage needs to be *told* is re-applied afterwards by
    // ApplyStageSettings: an element that has just joined is a new one, and remembers nothing.
    private Element CreateStage(PcmStage stage) => stage switch
    {
        PcmStage.Convert => GStreamerNames.Factories.AudioConvert
            .MakeRequired(GStreamerNames.Elements.Convert),
        PcmStage.Resample => Resampler(GStreamerNames.Elements.Resample),
        PcmStage.EqualiserUpCaps => GStreamerNames.Factories.CapsFilter
            .MakeRequired(GStreamerNames.Elements.EqualiserUpCaps),
        PcmStage.Equaliser => GStreamerNames.Factories.Equaliser10Bands
            .MakeRequired(GStreamerNames.Elements.Equaliser),
        PcmStage.EqualiserDownResample => Resampler(GStreamerNames.Elements.EqualiserDownResample),
        PcmStage.EqualiserDownCaps => GStreamerNames.Factories.CapsFilter
            .MakeRequired(GStreamerNames.Elements.EqualiserDownCaps),
        PcmStage.Volume => GStreamerNames.Factories.Volume.MakeRequired(GStreamerNames.Elements.Volume),
        PcmStage.OutputResample => Resampler(GStreamerNames.Elements.OutputResample),
        PcmStage.OutputCaps => GStreamerNames.Factories.CapsFilter
            .MakeRequired(GStreamerNames.Elements.OutputCaps),
        _ => throw new ArgumentOutOfRangeException(nameof(stage), stage, "Unknown PCM chain stage")
    };

    private Element Resampler(string elementName)
    {
        var resample = GStreamerNames.Factories.AudioResample.MakeRequired(elementName);
        ApplyResamplerQuality(resample);
        return resample;
    }

    // State the bridge holds but the elements carry, re-stated after a relink. Read under _lock because
    // each of these is written from the control thread while the streaming thread reads it.
    private void ApplyStageSettings()
    {
        float level;
        bool muted;
        int fixedOutputRate;
        lock (_lock)
        {
            level = _volumeLevel;
            muted = _isMuted;
            fixedOutputRate = _fixedOutputRate;
        }

        ApplyVolume(level, muted);
        ApplyOutputRate(fixedOutputRate);

        // Registering is what keeps the curve live; applying it is what the new element starts from.
        var equaliser = Stage(PcmStage.Equaliser);
        _equaliserController.ApplyGains(equaliser);
        _equaliserController.Register(equaliser);
    }

    // The fader is a filter like any other, so it is absent in bit-perfect output — where a fader is
    // exactly the kind of thing the mode promises is not in the way. The level is still remembered, and
    // comes back with the element when the mode is turned off.
    private void ApplyVolume(float level, bool muted)
    {
        if (Stage(PcmStage.Volume) is not { } volume)
        {
            return;
        }

        volume[GStreamerNames.Properties.Volume] = (double)level;
        volume[GStreamerNames.Properties.Mute] = muted;
    }
}