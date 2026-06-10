// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Diagnostics;
using Audora.Core;
using Gst;
using Gst.App;
using Microsoft.Extensions.Logging;
using Array = System.Array;
using Buffer = Gst.Buffer;
using DateTime = System.DateTime;
using GstState = Gst.State;
using Timer = System.Threading.Timer;

namespace Audora.Audio;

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
    private IPcmSampleProvider? _fadeProvider;
    private bool _isDisposed;
    private bool _isMuted;
    private DateTime _lastDiag = DateTime.MinValue;
    private DateTime _lastRecoveryAttempt = DateTime.MinValue;
    private string? _outputDevice;
    private float _primaryFactor = 1f;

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
        lock (_lock)
        {
            primary = _primaryProvider;
            fade = _fadeProvider;
            primaryFactor = _primaryFactor;
            fadeFactor = _fadeFactor;
            volume = _volumeLevel;
            muted = _isMuted;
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
            LogDiag(primary, fade, 0, 0, 0, primaryFactor, fadeFactor, volume, muted, silenceFlow);
            return;
        }

        var (primaryData, primaryEnded) = primary?.FillBuffer() ?? ([], false);
        var (fadeData, _) = fade?.FillBuffer() ?? ([], false);

        var primaryPeak = Peak(primaryData);
        var fadePeak = Peak(fadeData);

        byte[] output;
        if (fade is null || fadeFactor <= 0f)
        {
            output = primaryData;
        }
        else if (primary is null || primaryFactor <= 0f)
        {
            output = fadeData;
        }
        else
        {
            output = MixS16Le(primaryData, primaryFactor, fadeData, fadeFactor);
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
            LogDiag(primary, fade, output.Length, primaryPeak, fadePeak, primaryFactor, fadeFactor, volume, muted,
                flow);
        }
        else if (!primaryEnded)
        {
            var silenceFlow = PushSilence(isDiscont);
            WarnOnFlow(silenceFlow);
            LogDiag(primary, fade, 0, primaryPeak, fadePeak, primaryFactor, fadeFactor, volume, muted, silenceFlow);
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

    // Diagnostics for the cross-plugin switch wedge (DEBUG only). Logs the data path once per second:
    // whether OnNeedData still fires, what the providers are, the PushBuffer flow return, and the
    // gap between the PTS we're stamping and the sink's actual running time (a growing gap means
    // the autoaudiosink is blocked waiting on the clock for a future buffer).
    // [Conditional("DEBUG")] strips every call site (and its argument evaluation) in Release builds —
    // all arguments are pre-computed locals with no side effects, so stripping is safe. The method
    // body stays compiled (that is how Conditional works); only the calls disappear.
    [Conditional("DEBUG")]
    private void LogDiag(IPcmSampleProvider? primary, IPcmSampleProvider? fade, int outputBytes,
        int primaryPeak, int fadePeak, float primaryFactor, float fadeFactor, float volume, bool muted,
        FlowReturn flow)
    {
        var now = DateTime.UtcNow;
        if (now - _lastDiag < TimeSpan.FromSeconds(1))
        {
            return;
        }

        _lastDiag = now;

        var ptsMs = SamplesToNs(_samplesWritten) / 1_000_000.0;
        double runningMs = -1;
        try
        {
            var clock = _pipeline.Clock;
            if (clock != null)
            {
                runningMs = ((long)clock.Time - (long)_pipeline.BaseTime) / 1_000_000.0;
            }
        }
        catch
        {
            // best-effort
        }

        _logger.LogInformation(
            "PCM bridge diag: primary={Primary} fade={Fade} out={Out}B pPeak={PPeak} fPeak={FPeak} pFac={PFac:F2} fFac={FFac:F2} vol={Vol:F2} muted={Muted} flow={Flow} pts={Pts:F0}ms running={Running:F0}ms lag={Lag:F0}ms",
            primary != null, fade != null, outputBytes, primaryPeak, fadePeak, primaryFactor, fadeFactor,
            volume, muted, flow, ptsMs, runningMs, runningMs < 0 ? 0 : ptsMs - runningMs);
    }

    private static int Peak(byte[] s16le)
    {
        var peak = 0;
        for (var i = 0; i + 1 < s16le.Length; i += 2)
        {
            var sample = Math.Abs((int)(short)(s16le[i] | (s16le[i + 1] << 8)));
            if (sample > peak)
            {
                peak = sample;
            }
        }

        return peak;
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