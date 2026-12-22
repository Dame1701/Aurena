// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio.GStreamer.Native;
using Aurena.Core;
using Microsoft.Extensions.Logging;

namespace Albums.Plugin.Engine;

internal sealed class AlbumPcmProvider : IPcmSampleProvider, IDisposable
{
    private const double SeekEndGuardSeconds = 0.5;

    // AIFF and AIFF-C: the files aiffparse reads.
    private static readonly HashSet<string> AiffExtensions = new(StringComparer.OrdinalIgnoreCase) { ".aif", ".aiff", ".aifc" };

    // Ours, released after the pipeline: playbin and a plain pipeline both take references of their own.
    private readonly GstElement _appsink;
    private readonly GstBusWatch _busWatch;
    private readonly TimeSpan _estimatedDuration;
    private readonly Lock _lock = new();
    private readonly ILogger _logger;
    private readonly GstPipeline _pipeline;
    private readonly PrerollWatchdog _prerollWatchdog;
    private readonly Queue<byte[]> _samples = new();

    private readonly SourceFormatProbe _sourceProbe;
    private readonly PcmFormat _busFormat;
    private TimeSpan _effectiveDuration;

    // Serialises every state change this provider asks for, so the watchdog's restart cannot interleave with
    // Play or Pause and leave the pipeline in the state the engine asked for before the latest one.
    private readonly Lock _stateLock = new();
    private GstState _requestedState = GstState.Null;

    // What the decoder actually negotiated, learned from the appsink's caps once it prerolls. Zero-valued
    // (IsValid == false) until then, which is the signal the bridge waits on before pushing this
    // provider's bytes — see IPcmSampleProvider.Format.
    private PcmFormat _negotiatedFormat;

    private volatile bool _hasEnded;
    private volatile bool _hasFailed;
    private bool _isDisposed;

    // estimatedDuration is the scan-time estimate from track metadata — used as the timeline
    // ruler only until the decoder prerolls and reports a real, queryable duration. busFormat is the shape
    // the bridge wants the decoded audio in; its rate is a request, not a guarantee — see Format.
    public AlbumPcmProvider(string filePath, TimeSpan estimatedDuration, PcmFormat busFormat,
        bool sourceFormat, ILogger logger)
        : this(filePath, estimatedDuration, busFormat, sourceFormat, logger, PrerollWatchdog.DefaultPatience)
    {
    }

    internal AlbumPcmProvider(string filePath, TimeSpan estimatedDuration, PcmFormat busFormat,
        bool sourceFormat, ILogger logger, TimeSpan prerollPatience)
    {
        _estimatedDuration = estimatedDuration;
        _busFormat = busFormat;
        _logger = logger;

        _appsink = GstElement.MakeRequired("appsink", "audio-sink");
        _appsink["caps"] = RequestedCaps(busFormat, sourceFormat);
        _appsink["max-buffers"] = 16u;
        _appsink["drop"] = false;
        _appsink["sync"] = true;

        _sourceProbe = new SourceFormatProbe(logger);

        var uri = PlaybackUri.Resolve(filePath);
        _pipeline = IsAiff(filePath, uri) ? BuildAiffPipeline(filePath) : BuildPlaybin(uri.Uri);

        // GStreamer roots the callbacks until the appsink is finalised, after the pipeline and this provider have
        // both released it.
        new GstAppSink(_appsink).SetNewSampleCallback(OnNewSample, OnAppsinkEos);

        _busWatch = _pipeline.Bus.Watch(OnBusMessage);

        // A stream buffers for as long as the network makes it, and its source reports its own timeouts, so only
        // a local file is held to the watchdog's patience.
        _prerollWatchdog = new PrerollWatchdog(
            uri.IsStreamed ? System.Threading.Timeout.InfiniteTimeSpan : prerollPatience, RestartStalledPreroll,
            () => ReportFailure("The track did not start",
                $"The pipeline did not preroll within {prerollPatience.TotalSeconds:0.#} s, twice"));
    }

    // A local AIFF gets a fixed chain rather than playbin, so long as aiffparse is installed.
    private static bool IsAiff(string filePath, PlaybackUri uri)
        => !uri.IsStreamed
           && AiffExtensions.Contains(Path.GetExtension(filePath))
           && GstElement.IsAvailable("aiffparse");

    private GstPipeline BuildPlaybin(string uri)
    {
        var playbin = GstPipeline.Own(GstElement.MakeRequired("playbin"));
        playbin.SetText("uri", uri);

        // GST_PLAY_FLAG_AUDIO alone: no video, no subtitles, no soft volume.
        playbin["flags"] = 2;
        playbin["audio-sink"] = _appsink;
        playbin["audio-filter"] = _sourceProbe.Element;
        return playbin;
    }

    /// <summary>
    ///     <c>filesrc ! aiffparse ! source-probe ! audioconvert ! audioresample ! appsink</c>, linked before it
    ///     starts.
    /// </summary>
    /// <remarks>
    ///     decodebin can lose a race against aiffparse, which pushes from its own task the moment it is activated:
    ///     the first buffer arrives about 30 microseconds before decodebin links the pad, gets not-linked, and the
    ///     pipeline never prerolls (see <see cref="PrerollWatchdog" />). Here every pad is linked before the state
    ///     change, so there is no race to lose. The chain is the one playbin builds for an AIFF: the probe in the
    ///     audio-filter's place, then playsink's converter.
    /// </remarks>
    private GstPipeline BuildAiffPipeline(string filePath)
    {
        var pipeline = GstPipeline.Create("album-aiff");
        var source = pipeline.Add("filesrc");
        source.SetText("location", filePath);
        var parse = pipeline.Add("aiffparse");
        pipeline.AddShared(_sourceProbe.Element);
        var convert = pipeline.Add("audioconvert");
        var resample = pipeline.Add("audioresample");
        pipeline.AddShared(_appsink);

        source.Link(parse);
        parse.Link(_sourceProbe.Element);
        _sourceProbe.Element.Link(convert);
        convert.Link(resample);
        resample.Link(_appsink);
        return pipeline;
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;

        // Waits out a restart already in progress, so nothing else is driving the pipeline from here on.
        _prerollWatchdog.Dispose();
        _busWatch.Dispose();

        // Stops the pipeline, which joins the streaming threads, and only then releases it and its bus.
        _pipeline.Dispose();
        _appsink.Dispose();
        _sourceProbe.Dispose();
    }

    public event EventHandler? EndReached;

    /// <summary>
    ///     What the playing file actually is — codec, rate, width, channels — as the pipeline playing it
    ///     reports itself. Raised on the GLib loop thread; see <see cref="SourceFormatProbe.Resolved" />.
    /// </summary>
    public event Action<AudioSourceFormat>? SourceFormatResolved
    {
        add => _sourceProbe.Resolved += value;
        remove => _sourceProbe.Resolved -= value;
    }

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
        if (duration <= TimeSpan.Zero || _pipeline.QueryPosition() is not { } ns)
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

            // A flush-seek after end-of-stream restarts the pipeline, so it is no longer ended. Left set, the
            // provider would report "ended" the moment the queue empties, before any new samples arrive.
            // A failed pipeline stays ended: a seek cannot revive it.
            if (!_hasFailed)
            {
                _hasEnded = false;
            }
        }

        // Stop a hair shy of the end so a 100% seek can't land on end-of-stream and fire a
        // spurious EOS.
        var duration = ResolveEffectiveDuration();
        var targetSeconds = Math.Min(Math.Max(target.TotalSeconds, 0.0),
            Math.Max(duration.TotalSeconds - SeekEndGuardSeconds, 0.0));
        _pipeline.Seek((long)(targetSeconds * GstClock.Second));
    }

    public event Action<PlayerState>? StateChanged;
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

    public void Play() => RequestState(GstState.Playing);

    public void Pause() => RequestState(GstState.Paused);

    // Armed before the state lock is taken: the watchdog calls RestartStalledPreroll holding its own lock, so
    // taking the two in the other order here could deadlock.
    private void RequestState(GstState state)
    {
        _prerollWatchdog.Arm();
        lock (_stateLock)
        {
            _requestedState = state;
            _pipeline.SetState(state);
        }
    }

    // From NULL, so decodebin throws away the chain that lost the race and plugs a fresh one.
    private void RestartStalledPreroll()
    {
        lock (_stateLock)
        {
            _logger.LogWarning("Album provider: the pipeline did not preroll within its patience; starting it again");
            _pipeline.SetState(GstState.Null);
            _pipeline.SetState(_requestedState);
        }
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

        if (_pipeline.QueryDuration() is { } ns && ns > 0)
        {
            lock (_lock)
            {
                _effectiveDuration = TimeSpan.FromTicks(ns / 100);
                return _effectiveDuration;
            }
        }

        return _estimatedDuration;
    }

    // Runs on the streaming thread; GstAppSink turns an exception into a flow error.
    private GstFlowReturn OnNewSample(GstAppSink sink)
    {
        using var sample = sink.TryPullSample(TimeSpan.Zero);
        if (sample is null)
        {
            return GstFlowReturn.Ok;
        }

        var data = sample.ToArray();
        if (data.Length == 0)
        {
            return GstFlowReturn.Ok;
        }

        // The first sample is also where the negotiated format becomes knowable: caps are resolved by the time a
        // buffer exists. Read from the sample rather than the sink's pad so it always describes the block being
        // enqueued, even if a mid-stream renegotiation changes it.
        using (var caps = sample.GetCaps())
        {
            CaptureNegotiatedFormat(caps);
        }

        lock (_lock)
        {
            _samples.Enqueue(data);
        }

        return GstFlowReturn.Ok;
    }

    // The caps the decoder settled on for this block. The encoding and channel count are fixed by the
    // appsink's own caps so only the rate can surprise us, but all three are read back rather than assumed —
    // the bridge reconfigures itself from whatever this reports, so a wrong answer here is silent noise.
    private void CaptureNegotiatedFormat(GstCaps? caps)
    {
        if (caps is null || !caps.TryGetStructure(0, out var structure))
        {
            return;
        }

        if (!structure.TryGetInt("rate", out var rate) || !structure.TryGetInt("channels", out var channels))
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

    // What we ask the decoder to hand us, in two modes. Either way the rate is the one field left out, always.
    private static string RequestedCaps(PcmFormat busFormat, bool sourceFormat)
        => sourceFormat
            // Bit-perfect asks for interleaving and nothing else, so playbin's converter resolves every other
            // field to the decoder's own output and no conversion is inserted at all: the file's width reaches
            // the bus, a mono file stays mono and a multichannel one keeps its channels. Every field named
            // here is a conversion requested, which is exactly what that mode is promising not to do.
            ? "audio/x-raw,layout=interleaved"
            // Encoding and channel count are pinned -- the bus carries interleaved stereo float, and a mono
            // file is upmixed rather than played through a narrower bus. The rate is left unconstrained, so
            // playbin's converter chain resolves it to the decoder's own and no resampling happens here at
            // all: naming one would hand the conversion to a resampler nobody configures -- playbin builds
            // its own, at GStreamer's default quality -- and do it per file. Where the user has pinned an
            // output rate the bridge converts into it once, at the end of its chain, under the quality the
            // user actually set.
            : $"audio/x-raw,format={busFormat.SampleFormat.ToGStreamerFormat()},"
              + $"channels={busFormat.ChannelCount},layout=interleaved";

    // The engine's own vocabulary for what the pipeline is doing, so no GStreamer state leaves this class.
    internal static PlayerState ToPlayerState(GstState state)
        => state switch
        {
            GstState.Playing => PlayerState.Playing,
            GstState.Paused => PlayerState.Paused,
            _ => PlayerState.NoMedia
        };

    private void OnAppsinkEos()
    {
        lock (_lock)
        {
            _hasEnded = true;
        }
    }

    // Ends the stream so nothing goes on pulling at a pipeline that has stopped, but records *why* separately: an
    // error is not a track reaching its end, and the two were indistinguishable to everything downstream.
    private void ReportFailure(string message, string debug)
    {
        lock (_lock)
        {
            _hasEnded = true;
            _hasFailed = true;
        }

        Error?.Invoke(message, debug);
    }

    // Runs on the GLib loop thread as a native→managed bus watch callback. It must NEVER throw: an
    // exception unwinding into the native GLib frame can tear down the shared MainLoop, silently
    // killing all bus dispatch (including the output pipeline's spectrum/VU messages) for the rest
    // of the session while audio keeps flowing.
    private void OnBusMessage(GstMessage message)
    {
        try
        {
            switch (message.Type)
            {
                case GstMessageType.StateChanged:
                    if (message.IsFrom(_pipeline))
                    {
                        var (_, newState) = message.ParseStateChanged();

                        // NULL is reached only by a watchdog restart while the watch is still installed, and is
                        // no more the player's business than READY.
                        if (newState is not (GstState.Ready or GstState.Null))
                        {
                            StateChanged?.Invoke(ToPlayerState(newState));
                        }

                        // Reaching PAUSED means preroll finished, so the decoder has negotiated and the
                        // probe pad now carries the file's own format. PLAYING is asked too, for the case
                        // where this provider was built straight into a running pipeline.
                        if (newState is GstState.Paused or GstState.Playing)
                        {
                            _prerollWatchdog.Prerolled();
                            _sourceProbe.Report();

                            // The first sample only arrives once the pipeline plays. A next track waits prerolled
                            // until its fade is due, and the router declines a fade whose formats it cannot compare.
                            using var pad = _appsink.GetStaticPad("sink");
                            using var caps = pad?.GetCurrentCaps();
                            CaptureNegotiatedFormat(caps);
                        }
                    }

                    break;

                case GstMessageType.Tag:
                    using (var tags = message.ParseTag())
                    {
                        _sourceProbe.NoteTags(tags.View);
                    }

                    break;

                case GstMessageType.Element:
                    // Posted by decodebin before it gives up, via gst-pbutils' installer API — so the
                    // description is GStreamer's own and needs no parsing of its English error text.
                    if (message.MissingPluginDescription() is { Length: > 0 } missing)
                    {
                        MissingPlugin?.Invoke(missing);
                    }

                    break;

                case GstMessageType.Error:
                    var error = message.ParseError(out var debug);
                    ReportFailure(error, debug ?? string.Empty);
                    break;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Album PCM provider: bus message handler threw ({Type}) — swallowed to keep the GLib loop alive",
                message.Type);
        }
    }
}