// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core;
using GLib;
using Gst;
using Gst.App;
using Microsoft.Extensions.Logging;
using Array = System.Array;
using EventArgs = System.EventArgs;
using EventHandler = System.EventHandler;
using GstFormat = Gst.Format;
using GstState = Gst.State;
using GstConstants = Gst.Constants;
using SeekType = Gst.SeekType;
using Uri = System.Uri;

namespace Albums.Plugin.Engine;

internal sealed class AlbumPcmProvider : IPcmSampleProvider, IDisposable
{
    private const double SeekEndGuardSeconds = 0.5;

    private readonly AppSink _appsink;
    private readonly Bus _bus;
    private readonly TimeSpan _estimatedDuration;
    private readonly Lock _lock = new();
    private readonly ILogger _logger;
    private readonly Element _playbin;
    private readonly Queue<byte[]> _samples = new();

    // playbin's audio-filter is the last point in its chain that still sees the decoder's own output:
    // everything past it has been converted to the bus's float and upmixed to stereo. An identity is pure
    // passthrough, so holding one there costs nothing and makes the file's real width, rate and channel
    // count readable from the pipeline already playing it — no second pipeline over the same file.
    //
    // The element is kept in a field rather than dropped after it is installed: left to go out of scope,
    // its wrapper is finalized at some later GC and the reference released from there, on the GLib loop.
    // Deterministic release in Dispose is the point — a leaked element keeps its pads, and their parent.
    private readonly Element _sourceProbe;
    private readonly Pad? _sourceProbePad;
    private readonly PcmFormat _busFormat;
    private TimeSpan _effectiveDuration;

    // What the decoder actually negotiated, learned from the appsink's caps once it prerolls. Zero-valued
    // (IsValid == false) until then, which is the signal the bridge waits on before pushing this
    // provider's bytes — see IPcmSampleProvider.Format.
    private PcmFormat _negotiatedFormat;

    // Both are touched only from bus message handlers, which GStreamer delivers on the one GLib loop
    // thread, so they need no lock of their own.
    private string? _sourceCodecTag;
    private string? _sourceContainerTag;
    private AudioSourceFormat? _reportedSource;
    private volatile bool _hasEnded;
    private volatile bool _hasFailed;
    private bool _isDisposed;

    // estimatedDuration is the scan-time estimate from track metadata — used as the timeline
    // ruler only until the decoder prerolls and reports a real, queryable duration. busFormat is the shape
    // the bridge wants the decoded audio in; its rate is a request, not a guarantee — see Format.
    public AlbumPcmProvider(string filePath, TimeSpan estimatedDuration, PcmFormat busFormat,
        bool sourceFormat, ILogger logger)
    {
        _estimatedDuration = estimatedDuration;
        _busFormat = busFormat;
        _logger = logger;

        _playbin = ElementFactory.Make("playbin", null)
                   ?? throw new InvalidOperationException("Failed to create GStreamer playbin element");

        _playbin["uri"] = Uri.TryCreate(filePath, UriKind.Absolute, out var sourceUri)
                          && sourceUri.Scheme is "http" or "https" or "file"
            ? sourceUri.AbsoluteUri
            : new Uri(Path.GetFullPath(filePath)).AbsoluteUri;
        _playbin["flags"] = 2;

        _appsink = new AppSink("audio-sink");
        _appsink.Caps = Caps.FromString(RequestedCaps(busFormat, sourceFormat));
        _appsink.EmitSignals = true;
        _appsink.MaxBuffers = 16;
        _appsink.Drop = false;
        _appsink.Sync = true;

        _playbin["audio-sink"] = _appsink;

        _sourceProbe = ElementFactory.Make("identity", "source-probe")
                       ?? throw new InvalidOperationException("Failed to create GStreamer identity element");
        _playbin["audio-filter"] = _sourceProbe;

        // Taken once and held: each get/dispose cycle of a static pad leaves the element's reference count
        // one higher than it found it, so asking per message would leak a reference per bus message.
        _sourceProbePad = _sourceProbe.GetStaticPad("sink");

        _appsink.NewSample += OnNewSample;
        _appsink.Eos += OnAppsinkEos;

        _bus = _playbin.Bus ?? throw new InvalidOperationException("Failed to get playbin bus");
        _bus.AddSignalWatch();
        _bus.Message += OnBusMessage;
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;

        // SetState(Null) blocks until the streaming thread has stopped, so it must come
        // first: detaching handlers or freeing the pipeline while a NewSample/bus callback
        // is still in flight is a native use-after-free when a track is switched mid-buffer.
        _playbin.SetState(GstState.Null);

        _appsink.NewSample -= OnNewSample;
        _appsink.Eos -= OnAppsinkEos;
        _bus.Message -= OnBusMessage;
        _bus.RemoveSignalWatch();

        // The references we were handed for the probe and its pad, released now the pipeline is stopped
        // and no handler can still be reading caps through them. Pad first: it holds one on its element.
        _sourceProbePad?.Dispose();
        _sourceProbe.Dispose();

        _playbin.Dispose();
    }

    public event EventHandler? EndReached;

    /// <summary>
    ///     What the playing file actually is — codec, rate, width, channels — as the pipeline playing it
    ///     reports itself. Raised on the GLib loop thread, once per distinct answer: the codec tag and the
    ///     negotiated caps arrive in either order, so an early report carrying only the stream is followed
    ///     by a fuller one when the tag lands.
    /// </summary>
    public event Action<AudioSourceFormat>? SourceFormatResolved;

    public PcmFormat Format
    {
        get
        {
            lock (_lock)
            {
                return _negotiatedFormat;
            }
        }
    }

    public (byte[] Data, bool HasEnded) FillBuffer()
    {
        byte[]? data;
        bool hasEnded;
        lock (_lock)
        {
            _samples.TryDequeue(out data);
            hasEnded = _hasEnded && _samples.Count == 0;
        }

        if (hasEnded)
        {
            EndReached?.Invoke(this, EventArgs.Empty);
        }

        return (data ?? [], hasEnded);
    }

    public bool TryGetPosition(out TimeSpan position, out TimeSpan duration)
    {
        duration = ResolveEffectiveDuration();
        if (duration <= TimeSpan.Zero || !_playbin.QueryPosition(GstFormat.Time, out var ns))
        {
            position = TimeSpan.Zero;
            return false;
        }

        position = TimeSpan.FromTicks(ns / 100);
        return true;
    }

    public void Seek(TimeSpan target)
    {
        lock (_lock)
        {
            _samples.Clear();
        }

        // Stop a hair shy of the end so a 100% seek can't land on end-of-stream and fire a
        // spurious EOS.
        var duration = ResolveEffectiveDuration();
        var targetSeconds = Math.Min(Math.Max(target.TotalSeconds, 0.0),
            Math.Max(duration.TotalSeconds - SeekEndGuardSeconds, 0.0));
        var nanoseconds = (long)(targetSeconds * GstConstants.SECOND);

        _playbin.Seek(
            1.0,
            GstFormat.Time,
            SeekFlags.Flush | SeekFlags.Accurate,
            SeekType.Set, nanoseconds,
            SeekType.None, -1);
    }

    public event Action<GstState>? StateChanged;
    public event Action<string, string>? Error;

    /// <summary>
    ///     GStreamer has no plugin for part of this file, described the way it describes it ("Wavpack
    ///     decoder"). Separate from <see cref="Error" /> because the pipeline error that follows is a
    ///     *consequence*, not the cause: with the decoder missing the parser downstream of the gap stops
    ///     with "Internal data stream error", which is what the user was being shown. The useful fact is
    ///     only stated here.
    /// </summary>
    public event Action<string>? MissingPlugin;

    /// <summary>
    ///     Whether this pipeline stopped because it errored rather than because the track ended. Both end
    ///     the stream, so without this a file that could not be played reported a finish — and the player
    ///     advanced past it exactly as it would past a track that had played.
    /// </summary>
    public bool HasFailed => _hasFailed;

    public void Play()
    {
        _playbin.SetState(GstState.Playing);
    }

    public void Pause()
    {
        _playbin.SetState(GstState.Paused);
    }

    // The decoder-queried duration is the single source of truth for the timeline once the
    // stream has prerolled; cache it and fall back to the scan estimate until then.
    private TimeSpan ResolveEffectiveDuration()
    {
        lock (_lock)
        {
            if (_effectiveDuration > TimeSpan.Zero)
            {
                return _effectiveDuration;
            }
        }

        if (_playbin.QueryDuration(GstFormat.Time, out var ns) && ns > 0)
        {
            lock (_lock)
            {
                _effectiveDuration = TimeSpan.FromTicks(ns / 100);
                return _effectiveDuration;
            }
        }

        return _estimatedDuration;
    }

    private void OnNewSample(object? sender, SignalArgs e)
    {
        using var sample = _appsink.TryPullSample(0);
        if (sample == null)
        {
            return;
        }

        var buffer = sample.Buffer;
        if (buffer == null)
        {
            return;
        }

        if (!buffer.Map(out var mapInfo, MapFlags.Read))
        {
            return;
        }

        try
        {
            if (mapInfo.Data.Length == 0)
            {
                return;
            }

            // The first sample is also where the negotiated format becomes knowable: caps are resolved by
            // the time a buffer exists. Read it from the sample rather than the sink's static pad so it
            // always describes the block being enqueued, even if a mid-stream renegotiation changes it.
            CaptureNegotiatedFormat(sample.Caps);

            var data = new byte[mapInfo.Data.Length];
            Array.Copy(mapInfo.Data, data, data.Length);
            lock (_lock)
            {
                _samples.Enqueue(data);
            }
        }
        finally
        {
            buffer.Unmap(mapInfo);
        }
    }

    // The caps the decoder settled on for this block. The encoding and channel count are fixed by the
    // appsink's own caps so only the rate can surprise us, but all three are read back rather than assumed —
    // the bridge reconfigures itself from whatever this reports, so a wrong answer here is silent noise.
    private void CaptureNegotiatedFormat(Caps? caps)
    {
        if (caps is null || caps.Size == 0)
        {
            return;
        }

        var structure = caps.GetStructure(0);
        if (!structure.GetInt("rate", out var rate) || !structure.GetInt("channels", out var channels))
        {
            return;
        }

        var sampleFormat = PcmSampleFormatExtensions.FromGStreamerFormat(structure.GetString("format"));
        if (sampleFormat is null)
        {
            return;
        }

        var negotiated = new PcmFormat(rate, channels, sampleFormat.Value);
        lock (_lock)
        {
            if (_negotiatedFormat == negotiated)
            {
                return;
            }

            _negotiatedFormat = negotiated;
        }

        _logger.LogDebug("Album provider: decoder negotiated {Format}", negotiated);
    }

    // What we ask the decoder to hand us. The encoding and channel count are always pinned — the bus carries
    // interleaved stereo float, and a mono file is upmixed rather than played through a narrower bus — so
    // the rate is the one field left out, always.
    //
    // Left unconstrained, playbin's converter chain resolves the rate to the decoder's own and no resampling
    // happens here at all. Naming one instead would hand the conversion to a resampler nobody configures —
    // playbin builds its own, at GStreamer's default quality — and do it per file. Where the user has pinned
    // an output rate the bridge converts into it once, at the end of its chain, under the quality the user
    // actually set.
    // Bit-perfect asks for interleaving and nothing else, so playbin's converter resolves every other field
    // to the decoder's own output and no conversion is inserted at all: the file's width reaches the bus,
    // a mono file stays mono and a multichannel one keeps its channels. Every field named here is a
    // conversion requested, which is exactly what that mode is promising not to do.
    private static string RequestedCaps(PcmFormat busFormat, bool sourceFormat)
        => sourceFormat
            ? "audio/x-raw,layout=interleaved"
            : $"audio/x-raw,format={busFormat.SampleFormat.ToGStreamerFormat()},"
              + $"channels={busFormat.ChannelCount},layout=interleaved";

    private void OnAppsinkEos(object? sender, EventArgs e)
    {
        lock (_lock)
        {
            _hasEnded = true;
        }
    }

    // What the file is, read off the pipeline playing it. Called from the bus handlers as each half of the
    // answer arrives — the codec tag and the negotiated caps, in either order — and reports only when the
    // answer changes, so whichever lands second is what completes it.
    private void TryReportSourceFormat()
    {
        if (_sourceProbePad is null)
        {
            return;
        }

        // Transfer-full: this reference is ours to release, and the structure below is borrowed from it —
        // so every field must be read before the caps go, not after.
        using var caps = _sourceProbePad.CurrentCaps;
        if (caps is null || caps.Size == 0)
        {
            return;
        }

        var structure = caps.GetStructure(0);
        if (!structure.GetInt("rate", out var rate) || !structure.GetInt("channels", out var channels))
        {
            return;
        }

        var source = PipelineSourceFormat.From(
            _sourceCodecTag, _sourceContainerTag, structure.GetString("format"), rate, channels);
        if (source is null || source == _reportedSource)
        {
            return;
        }

        _reportedSource = source;
        _logger.LogDebug("Album provider: source is {Source}", source);
        SourceFormatResolved?.Invoke(source.Value);
    }

    // Runs on the GLib loop thread as a native→managed signal callback. It must NEVER throw: an
    // exception unwinding into the native GLib frame can tear down the shared MainLoop, silently
    // killing all bus dispatch (including the output pipeline's spectrum/VU messages) for the rest
    // of the session while audio keeps flowing.
    private void OnBusMessage(object? sender, MessageArgs e)
    {
        try
        {
            switch (e.Message.Type)
            {
                case MessageType.StateChanged:
                    if (e.Message.Src == _playbin)
                    {
                        e.Message.ParseStateChanged(out _, out var newState, out _);
                        if (newState != GstState.Ready)
                        {
                            StateChanged?.Invoke(newState);
                        }

                        // Reaching PAUSED means preroll finished, so the decoder has negotiated and the
                        // probe pad now carries the file's own format. PLAYING is asked too, for the case
                        // where this provider was built straight into a running pipeline.
                        if (newState is GstState.Paused or GstState.Playing)
                        {
                            TryReportSourceFormat();
                        }
                    }

                    break;

                case MessageType.Tag:
                    using (var tags = e.Message.ParseTag())
                    {
                        if (tags.GetString(GstConstants.TAG_AUDIO_CODEC, out var codec)
                            && !string.IsNullOrWhiteSpace(codec))
                        {
                            _sourceCodecTag = codec;
                        }

                        // A container of raw PCM has no codec to decode and so posts no audio-codec tag at
                        // all — an AIFF names itself only here. Kept as the fallback rather than the answer;
                        // PipelineSourceFormat reads it only when there is no codec tag.
                        if (tags.GetString(GstConstants.TAG_CONTAINER_FORMAT, out var container)
                            && !string.IsNullOrWhiteSpace(container))
                        {
                            _sourceContainerTag = container;
                        }
                    }

                    TryReportSourceFormat();
                    break;

                case MessageType.Element:
                    // Posted by decodebin before it gives up, via gst-pbutils' installer API — so the
                    // description is GStreamer's own and needs no parsing of its English error text.
                    if (Gst.PbUtils.Global.IsMissingPluginMessage(e.Message)
                        && Gst.PbUtils.Global.MissingPluginMessageGetDescription(e.Message) is
                            { Length: > 0 } missing)
                    {
                        MissingPlugin?.Invoke(missing);
                    }

                    break;

                case MessageType.Error:
                    e.Message.ParseError(out var err, out var debug);
                    lock (_lock)
                    {
                        // Ends the stream so nothing goes on pulling at a pipeline that has stopped, but
                        // records *why* separately: an error is not a track reaching its end, and the two
                        // were indistinguishable to everything downstream.
                        _hasEnded = true;
                        _hasFailed = true;
                    }

                    Error?.Invoke(err?.Message ?? "Unknown error", debug ?? string.Empty);
                    break;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Album PCM provider: bus message handler threw ({Type}) — swallowed to keep the GLib loop alive",
                e.Message.Type);
        }
    }
}