// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core;
using Gst;
using Gst.App;
using Microsoft.Extensions.Logging;
using Array = System.Array;
using Buffer = Gst.Buffer;
using DateTime = System.DateTime;
using GstState = Gst.State;
using Timer = System.Threading.Timer;

namespace Aurena.Audio;

public sealed class GStreamerPcmBridge : IDisposable, IPcmBridge
{
    private static readonly TimeSpan RecoveryThrottle = TimeSpan.FromSeconds(2);

    private readonly AppSrc _appSrc;
    private readonly Bus _bus;
    private readonly int _channelCount;
    private readonly Element? _equalizer;
    private readonly GStreamerEqualizerController _equalizerController;
    private readonly Lock _lock = new();
    private readonly ILogger<GStreamerPcmBridge> _logger;
    private readonly Pipeline _pipeline;
    private readonly int _sampleRate;
    private readonly Element _sinkSource = null!;
    private readonly GStreamerSpectrumProcessor _spectrumProcessor;
    private Element _audioSink = null!;
    private volatile bool _discont;
    private float _fadeFactor;
    private byte[] _fadeLeftover = [];
    private IPcmSampleProvider? _fadeProvider;
    private bool _isDisposed;
    private bool _isMuted;
    private DateTime _lastRecoveryAttempt = DateTime.MinValue;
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
    private long _samplesWritten;
    private volatile bool _seekPending;
    private GstState _targetState = GstState.Paused;
    private float _volumeLevel = 1f;

    internal GStreamerPcmBridge(
        int sampleRate,
        int channelCount,
        GStreamerEqualizerController equalizerController,
        GStreamerSpectrumProcessor spectrumProcessor,
        ILogger<GStreamerPcmBridge> logger)
    {
        _sampleRate = sampleRate;
        _channelCount = channelCount;
        _equalizerController = equalizerController;
        _spectrumProcessor = spectrumProcessor;
        _logger = logger;

        _appSrc = new AppSrc("src");
        _appSrc.Caps = Caps.FromString(
            $"audio/x-raw,format=S16LE,rate={sampleRate},channels={channelCount},layout=interleaved");
        _appSrc.Format = Format.Time;

        var audioConvert = ElementFactory.Make("audioconvert", "convert")
                           ?? throw new InvalidOperationException("Failed to create audioconvert element");
        var audioResample = ElementFactory.Make("audioresample", "resample")
                            ?? throw new InvalidOperationException("Failed to create audioresample element");
        _equalizer = ElementFactory.Make("equalizer-10bands", "eq");
        var spectrum = TryBuildSpectrum();
        _audioSink = CreateAudioSink(_outputDevice);

        _pipeline = new Pipeline("pcm");

        var chain = new List<Element> { _appSrc, audioConvert, audioResample };
        if (_equalizer != null)
        {
            chain.Add(_equalizer);
        }

        if (spectrum != null)
        {
            chain.Add(spectrum);
        }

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

        _equalizerController.ApplyGains(_equalizer);
        _equalizerController.Register(_equalizer);

        _appSrc.NeedData += OnNeedData;

        _bus = _pipeline.Bus ?? throw new InvalidOperationException("Failed to get pipeline bus");
        _bus.AddSignalWatch();
        _bus.Message += OnBusMessage;

        _pipeline.SetState(GstState.Paused);
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;

        _recoveryRetryTimer?.Dispose();

        _appSrc.NeedData -= OnNeedData;
        _bus.Message -= OnBusMessage;
        _bus.RemoveSignalWatch();

        _equalizerController.Unregister(_equalizer);
        _pipeline.SetState(GstState.Null);
        _pipeline.Dispose();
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
            if (_isDisposed)
            {
                return;
            }

            var clamped = Math.Clamp(value, 0f, 1f);
            lock (_lock)
            {
                _isMuted = clamped <= 0f;
                if (!_isMuted)
                {
                    _volumeLevel = clamped;
                }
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
        if (_isDisposed)
        {
            return;
        }

        var normalized = string.IsNullOrWhiteSpace(deviceName) ? null : deviceName;
        lock (_lock)
        {
            if (normalized == _outputDevice)
            {
                return;
            }

            _outputDevice = normalized;
        }

        _logger.LogInformation("PCM bridge: routing audio output to {Device}", normalized ?? "default");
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
                _discont = true;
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
                _discont = true;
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

    // Discards audio already rendered into the sink's ring buffer so a resume after Stop doesn't play
    // a stale tail. The timeline resets to zero alongside our sample counter (mirroring the recovery
    // path) so the next buffer's PTS lines up with the post-flush running time. Only for Stop — a user
    // pause must keep its buffer so resume continues seamlessly, so this is never called from Pause().
    public void Flush()
    {
        _pipeline.SendEvent(Event.NewFlushStart());
        _pipeline.SendEvent(Event.NewFlushStop(true));
        lock (_lock)
        {
            _samplesWritten = 0;
            _discont = true;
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
        _discont = true;
        _seekPending = false;
    }

    public event EventHandler? EndOfStreamReached;

    private void OnNeedData(object? sender, NeedDataArgs e)
    {
        IPcmSampleProvider? primary, fade;
        float primaryFactor, fadeFactor, volume;
        bool muted;
        byte[] primaryLeftover, fadeLeftover;
        lock (_lock)
        {
            primary = _primaryProvider;
            fade = _fadeProvider;
            primaryFactor = _primaryFactor;
            fadeFactor = _fadeFactor;
            volume = _volumeLevel;
            muted = _isMuted;
            primaryLeftover = _primaryLeftover;
            fadeLeftover = _fadeLeftover;
        }

        var isDiscont = _discont;
        if (isDiscont)
        {
            _discont = false;
        }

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
            primaryData = FitToBlock(primary, primaryData, ref primaryEnded, ref primaryLeftover, blockBytes);
            fadeData = FitToBlock(fade, fadeData, ref fadeEnded, ref fadeLeftover, blockBytes);
            output = MixS16Le(primaryData, primaryFactor, fadeData, fadeFactor);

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
            ApplySoftwareVolume(output, volume, muted);
            using var buffer = new Buffer(output);
            buffer.Pts = SamplesToNs(_samplesWritten);
            buffer.Duration = SamplesToNs(samples);
            if (isDiscont)
            {
                buffer.SetFlags(BufferFlags.Discont);
            }

            _samplesWritten += samples;
            var flow = _appSrc.PushBuffer(buffer);
            WarnOnFlow(flow);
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
        using var silence = new Buffer(new byte[silenceBytes]);
        silence.Pts = SamplesToNs(_samplesWritten);
        silence.Duration = SamplesToNs(silenceSamples);
        if (isDiscont)
        {
            silence.SetFlags(BufferFlags.Discont);
        }

        _samplesWritten += silenceSamples;
        return _appSrc.PushBuffer(silence);
    }

    private ulong SamplesToNs(long samples)
    {
        return (ulong)(samples * 1_000_000_000L / _sampleRate);
    }

    // A non-OK flow return from appsrc is a genuine runtime problem (downstream wedged, EOS, etc.)
    // worth surfacing in Release as well, so this stays unconditional.
    private void WarnOnFlow(FlowReturn flow)
    {
        if (flow != FlowReturn.Ok)
        {
            _logger.LogWarning("PCM bridge: appsrc PushBuffer returned {Flow}", flow);
        }
    }

    private void OnBusMessage(object sender, MessageArgs e)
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
                _samplesWritten = 0;
                _discont = true;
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
            var pulse = ElementFactory.Make("pulsesink", "sink")
                        ?? throw new InvalidOperationException("Failed to create pulsesink element");
            pulse["device"] = device;
            return pulse;
        }

        return ElementFactory.Make("autoaudiosink", "sink")
               ?? throw new InvalidOperationException("Failed to create autoaudiosink element");
    }

    private static void ApplySoftwareVolume(byte[] data, float volume, bool muted)
    {
        if (muted || volume <= 0f)
        {
            Array.Clear(data);
            return;
        }

        if (Math.Abs(volume - 1f) < 0.001f)
        {
            return;
        }

        for (var i = 0; i < data.Length - 1; i += 2)
        {
            var sample = (short)(data[i] | (data[i + 1] << 8));
            var scaled = (short)Math.Clamp((int)(sample * volume), short.MinValue, short.MaxValue);
            data[i] = (byte)(scaled & 0xFF);
            data[i + 1] = (byte)((scaled >> 8) & 0xFF);
        }
    }

    // Grow `head` to at least `blockBytes` by pulling further chunks from `provider`, carrying any
    // surplus beyond the block into `leftover` for the next callback (and consuming any surplus left
    // there last time first). Keeps a fine-grained provider sample-aligned with a coarse co-playing
    // one during a crossfade. Stops short if the stream ends or momentarily has nothing buffered —
    // the mix tolerates a short block, and the next callback resumes from the leftover.
    private static byte[] FitToBlock(IPcmSampleProvider provider, byte[] head, ref bool ended,
        ref byte[] leftover, int blockBytes)
    {
        var block = leftover.Length > 0 ? Concat(leftover, head) : head;
        leftover = [];

        while (block.Length < blockBytes && !ended)
        {
            var (more, moreEnded) = provider.FillBuffer();
            ended |= moreEnded;
            if (more.Length == 0)
            {
                break;
            }

            block = Concat(block, more);
        }

        if (block.Length > blockBytes)
        {
            leftover = block[blockBytes..];
            block = block[..blockBytes];
        }

        return block;
    }

    private static byte[] Concat(byte[] first, byte[] second)
    {
        var result = new byte[first.Length + second.Length];
        Array.Copy(first, 0, result, 0, first.Length);
        Array.Copy(second, 0, result, first.Length, second.Length);
        return result;
    }

    private static byte[] MixS16Le(byte[] primary, float primaryFactor, byte[] fade, float fadeFactor)
    {
        var sampleCount = Math.Max(primary.Length, fade.Length) / 2;
        var output = new byte[sampleCount * 2];

        for (var i = 0; i < sampleCount; i++)
        {
            var byteIndex = i * 2;

            var primarySample = 0;
            if (byteIndex + 1 < primary.Length)
            {
                primarySample = (short)(primary[byteIndex] | (primary[byteIndex + 1] << 8));
            }

            var fadeSample = 0;
            if (byteIndex + 1 < fade.Length)
            {
                fadeSample = (short)(fade[byteIndex] | (fade[byteIndex + 1] << 8));
            }

            var mixed = (int)(primarySample * primaryFactor + fadeSample * fadeFactor);
            var clamped = (short)Math.Clamp(mixed, short.MinValue, short.MaxValue);

            output[byteIndex] = (byte)(clamped & 0xFF);
            output[byteIndex + 1] = (byte)((clamped >> 8) & 0xFF);
        }

        return output;
    }

    private static Element? TryBuildSpectrum()
    {
        try
        {
            var spectrum = ElementFactory.Make("spectrum", null);
            if (spectrum == null)
            {
                return null;
            }

            spectrum["bands"] = (uint)10;
            spectrum["threshold"] = -80;
            spectrum["post-messages"] = true;
            spectrum["interval"] = (ulong)16_000_000;
            spectrum["message-magnitude"] = true;
            spectrum["message-phase"] = false;
            try
            {
                spectrum["frequency-scale"] = (uint)1;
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