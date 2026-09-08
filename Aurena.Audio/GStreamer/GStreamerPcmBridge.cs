// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Audio.Pcm;
using Aurena.Core;
using Gst;
using Gst.App;
using Microsoft.Extensions.Logging;
using Buffer = Gst.Buffer;
using DateTime = System.DateTime;
using GstState = Gst.State;
using Timer = System.Threading.Timer;

namespace Aurena.Audio.GStreamer;

public sealed class GStreamerPcmBridge : IDisposable, IPcmBridge
{
    private static readonly TimeSpan RecoveryThrottle = TimeSpan.FromSeconds(2);

    private readonly AppSrc _appSrc;
    private readonly Bus _bus;
    private readonly int _channelCount;
    private readonly Element? _equaliser;
    private readonly GStreamerEqualiserController _equaliserController;
    private readonly Lock _lock = new();
    private readonly ILogger<GStreamerPcmBridge> _logger;
    private readonly Pipeline _pipeline;
    private readonly int _sampleRate;
    private readonly Element _sinkSource;
    private readonly GStreamerSpectrumProcessor _spectrumProcessor;

    // The user's fader, deliberately the LAST filter before the sink — downstream of the spectrum tap the
    // VU meter reads, so the bars show the track's own level rather than tracking the volume slider (and
    // keep moving while muted). Applying volume to the PCM before pushing it in would put the fader
    // upstream of that tap; see the note on the chain in the constructor.
    private readonly Element _volume;
    private Element _audioSink;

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
        int sampleRate,
        int channelCount,
        GStreamerEqualiserController equaliserController,
        GStreamerSpectrumProcessor spectrumProcessor,
        ILogger<GStreamerPcmBridge> logger)
    {
        _sampleRate = sampleRate;
        _channelCount = channelCount;
        _equaliserController = equaliserController;
        _spectrumProcessor = spectrumProcessor;
        _logger = logger;

        _appSrc = new AppSrc(GStreamerNames.Elements.Source);
        _appSrc.Caps = Caps.FromString(GStreamerNames.RawPcmCaps(sampleRate, channelCount));
        _appSrc.Format = Format.Time;

        var audioConvert = GStreamerNames.Factories.AudioConvert.MakeRequired(GStreamerNames.Elements.Convert);
        var audioResample = GStreamerNames.Factories.AudioResample.MakeRequired(GStreamerNames.Elements.Resample);

        var spectrum = TryBuildSpectrum();

        _equaliser = GStreamerNames.Factories.Equaliser10Bands.MakeOptional(GStreamerNames.Elements.Equaliser);
        _audioSink = CreateAudioSink(_outputDevice);
        _pipeline = new Pipeline(GStreamerNames.Elements.Pipeline);

        var chain = new List<Element>
        {
            _appSrc,
            audioConvert,
            audioResample
        };
        if (_equaliser != null)
        {
            chain.Add(_equaliser);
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

        _equaliserController.ApplyGains(_equaliser);
        _equaliserController.Register(_equaliser);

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
        lock (_lock)
        {
            primary = _primaryProvider;
            fade = _fadeProvider;
            primaryFactor = _primaryFactor;
            fadeFactor = _fadeFactor;
            loudnessGain = _loudnessGain;
            primaryLeftover = _primaryLeftover;
            fadeLeftover = _fadeLeftover;
        }

        var isDiscont = _discont.Consume();

        if (primary is null && fade is null)
        {
            var silenceFlow = PushSilence(isDiscont);
            WarnOnFlow(silenceFlow);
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
            output = PcmMix.MixS16Le(primaryData, primaryFactor, fadeData, fadeFactor);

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
            var samples = output.Length / (_channelCount * 2);
            // Per-track loudness normalisation only — it runs before the EQ element downstream, which is
            // what makes it the pre-EQ gain stage. The user's fader is NOT applied here: it is the _volume
            // element at the end of the chain, past the spectrum tap the VU meter reads.
            PcmMix.ApplyGain(output, loudnessGain);
            WarnOnFlow(StampAndPush(output, samples, isDiscont));
        }
        else if (!primaryEnded)
        {
            var silenceFlow = PushSilence(isDiscont);
            WarnOnFlow(silenceFlow);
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

    private FlowReturn PushSilence(bool isDiscont)
    {
        var silenceSamples = _sampleRate / 50;
        var silenceBytes = silenceSamples * _channelCount * 2;
        return StampAndPush(new byte[silenceBytes], silenceSamples, isDiscont);
    }

    // Wrap a PCM block in a buffer stamped with the running PTS, advance the sample counter, and push it to
    // appsrc. The Pts read and the Add must bracket every push from both the data and silence paths so the
    // timeline never skips or repeats — keeping that in one place is the point of this method.
    private FlowReturn StampAndPush(byte[] data, int samples, bool isDiscont)
    {
        using var buffer = new Buffer(data);
        buffer.Pts = SamplesToNs(Interlocked.Read(ref _samplesWritten));
        buffer.Duration = SamplesToNs(samples);
        if (isDiscont)
        {
            buffer.SetFlags(BufferFlags.Discont);
        }

        Interlocked.Add(ref _samplesWritten, samples);
        return _appSrc.PushBuffer(buffer);
    }

    private ulong SamplesToNs(long samples)
        => (ulong)(samples * 1_000_000_000L / _sampleRate);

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
    // current output device. PTS restarts at zero because the NULL→PLAYING cycle starts a fresh segment.
    // The loop re-applies any output device that changed mid-rebuild, so a switch can't be lost to a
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
                lock (_lock)
                {
                    device = _outputDevice;
                    target = _targetState;
                }

                _pipeline.SetState(GstState.Null);
                _sinkSource.Unlink(_audioSink);
                _pipeline.Remove(_audioSink);
                _audioSink = CreateAudioSink(device);
                _pipeline.Add(_audioSink);
                _sinkSource.Link(_audioSink);
                Interlocked.Exchange(ref _samplesWritten, 0);
                _discont.Set();
                _pipeline.SetState(target);

                lock (_lock)
                {
                    if (device == _outputDevice)
                    {
                        break;
                    }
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

    private static Element CreateAudioSink(string? device)
    {
        if (!string.IsNullOrEmpty(device))
        {
            var pulse = GStreamerNames.Factories.PulseSink.MakeRequired(GStreamerNames.Elements.Sink);
            pulse[GStreamerNames.Properties.Device] = device;
            return pulse;
        }

        return GStreamerNames.Factories.AutoAudioSink.MakeRequired(GStreamerNames.Elements.Sink);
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