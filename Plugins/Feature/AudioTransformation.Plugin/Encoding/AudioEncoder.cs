// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using AudioTransformation.Plugin.TrackSplitter;
using Aurena.Audio.GStreamer;
using Gst;
using Gst.App;
using Microsoft.Extensions.Logging;
using Buffer = Gst.Buffer;
using Constants = Gst.Constants;
using Stream = System.IO.Stream;
using Task = System.Threading.Tasks.Task;
using Value = GLib.Value;

namespace AudioTransformation.Plugin.Encoding;

/// <summary>
///     Encodes one audio file into another format via GStreamer, applying an encoding profile's settings. The
///     single shared encode seam: the CD ripper, the track splitter, and the workflow <c>encode</c> node all
///     produce output the same way. The pipeline is
///     <c>
///         filesrc → decodebin → audioconvert → audioresample →
///         &lt;profile encoder&gt; → filesink
///     </c>
///     , so it accepts any decodable input (WAV from a rip, FLAC/MP3 from
///     the library) and emits the profile's format.
/// </summary>
internal interface IAudioEncoder
{
    Task EncodeAsync(
        string inputPath,
        string outputPath,
        EncodingProfileItem profile,
        IProgress<double>? progress,
        CancellationToken cancellationToken);

    /// <summary>
    ///     Encodes <paramref name="inputPath" /> and writes the profile's format to <paramref name="output" />
    ///     <i>progressively</i> — each encoded buffer is pushed to the stream as GStreamer produces it, so an
    ///     HTTP client can start playing after the first buffer instead of waiting for the whole file. Same
    ///     pipeline as <see cref="EncodeAsync" /> but terminating in an <c>appsink</c> we pull from, rather than
    ///     a <c>filesink</c>. No progress: for a live stream the meaningful signal is the bytes themselves.
    ///     <paramref name="maxBitRateKbps" /> caps the encoded bitrate (0 = the profile's own rate), for a
    ///     client that asked to stream within a bandwidth budget.
    /// </summary>
    Task EncodeToStreamAsync(
        string inputPath,
        Stream output,
        EncodingProfileItem profile,
        int maxBitRateKbps,
        CancellationToken cancellationToken);

    /// <summary>
    ///     Encodes raw interleaved 16-bit little-endian PCM read from <paramref name="pcm" /> (at
    ///     <paramref name="sampleRate" /> / <paramref name="channels" />) to <paramref name="output" />
    ///     progressively, exactly like <see cref="EncodeToStreamAsync" /> but sourced from an <c>appsrc</c>
    ///     instead of <c>filesrc → decodebin</c>. It's the entry point for audio GStreamer can't decode — a
    ///     retro tune synthesised on the fly — where the source produces PCM directly. Reading
    ///     <paramref name="pcm" /> drives the synthesis, so a slow client throttles it via backpressure.
    /// </summary>
    Task EncodePcmToStreamAsync(
        Stream pcm,
        int sampleRate,
        int channels,
        Stream output,
        EncodingProfileItem profile,
        int maxBitRateKbps,
        CancellationToken cancellationToken);
}

internal sealed class GStreamerAudioEncoder(
    IEnumerable<IEncodingFormatDescriptor> formatDescriptors,
    ILogger<GStreamerAudioEncoder> logger,
    TimeProvider? clock = null,
    TimeSpan? stallPatience = null) : IAudioEncoder
{
    // How long a pipeline may make no progress at all before we stop waiting on it. Generous on purpose: a
    // big file on a cold cache can take a while to pre-roll, and this must never cut short honest work — it
    // only has to be finite. The tests shorten it to keep themselves quick.
    internal static readonly TimeSpan DefaultStallPatience = TimeSpan.FromSeconds(60);

    public async Task EncodeAsync(
        string inputPath,
        string outputPath,
        EncodingProfileItem profile,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        GStreamerInit.EnsureInitialized();

        await Task.Run(() =>
        {
            var (pipeline, encoder) = BuildFrontEnd(inputPath, profile, "encode", false, 0);
            var sink = Make("filesink");
            sink["location"] = outputPath;
            pipeline.Add(sink);

            if (!encoder.Link(sink))
            {
                throw new InvalidOperationException("Failed to link encoder → filesink.");
            }

            var bus = pipeline.Bus;
            pipeline.SetState(State.Playing);
            long totalNs = -1;
            long lastNs = -1;
            var stall = NewStallGuard();

            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    using var msg = bus.TimedPopFiltered(Constants.SECOND / 2, MessageType.Eos | MessageType.Error);
                    if (msg is not null)
                    {
                        if (msg.Type == MessageType.Eos)
                        {
                            progress?.Report(1.0);
                            break;
                        }

                        msg.ParseError(out var err, out var debug);
                        logger.LogError("GStreamer encode error: {Error} [{Debug}]", err.Message, debug);
                        throw new InvalidOperationException($"GStreamer encode error: {err.Message}");
                    }

                    if (totalNs <= 0)
                    {
                        pipeline.QueryDuration(Format.Time, out totalNs);
                    }

                    // Position is asked for whether or not the duration is known, because the two answer
                    // different questions: the duration is only needed to turn a position into a fraction to
                    // report, while the position moving is the evidence that the pipeline is still encoding.
                    // Tying the one to the other would give up on a file whose length decodebin cannot state
                    // even while it encoded perfectly well.
                    var positioned = pipeline.QueryPosition(Format.Time, out var pos);
                    if (positioned && pos > lastNs)
                    {
                        lastNs = pos;
                        stall.Progressed();
                    }

                    if (positioned && totalNs > 0)
                    {
                        progress?.Report(Math.Clamp((double)pos / totalNs, 0, 0.99));
                    }

                    if (stall.HasStalled)
                    {
                        logger.LogError(
                            "GStreamer encode of {Input} made no progress for {Patience} and posted neither "
                            + "end-of-stream nor an error — giving up on it", inputPath, stall.Patience);
                        throw new TimeoutException(
                            $"The encode pipeline made no progress for {stall.Patience}.");
                    }
                }
            }
            finally
            {
                bus.Release();
                pipeline.Destroy();
            }

            cancellationToken.ThrowIfCancellationRequested();
        }, CancellationToken.None);
    }

    public async Task EncodeToStreamAsync(
        string inputPath,
        Stream output,
        EncodingProfileItem profile,
        int maxBitRateKbps,
        CancellationToken cancellationToken)
    {
        GStreamerInit.EnsureInitialized();

        var (pipeline, encoder) =
            BuildFrontEnd(inputPath, profile, "encode-stream", true, maxBitRateKbps);
        var (appsink, bus) = AttachStreamSink(pipeline, encoder);

        pipeline.SetState(State.Playing);
        try
        {
            await DrainToStreamAsync(appsink, bus, output, cancellationToken);
        }
        finally
        {
            pipeline.SetState(State.Null);
            bus.Release();
            appsink.Dispose();
            pipeline.Destroy();
        }
    }

    public async Task EncodePcmToStreamAsync(
        Stream pcm,
        int sampleRate,
        int channels,
        Stream output,
        EncodingProfileItem profile,
        int maxBitRateKbps,
        CancellationToken cancellationToken)
    {
        GStreamerInit.EnsureInitialized();

        // appsrc → audioconvert → resample → encoder: the same tail as the file path, but fed raw PCM we push
        // rather than a decoded file. Block gives backpressure (a full queue stalls the pusher, which stalls
        // the synthesis reading the PCM stream), so a slow client throttles the tune instead of racing ahead.
        var pipeline = new Pipeline("encode-pcm-stream");
        var src = new AppSrc("src")
        {
            Caps = Caps.FromString(
                $"audio/x-raw,format=S16LE,layout=interleaved,rate={sampleRate},channels={channels}"),
            Block = true
        };
        src.SetProperty("format", new Value(Format.Time));
        var convert = Make("audioconvert");
        var resample = Make("audioresample");
        var encoder = BuildEncoder(profile, true, maxBitRateKbps);

        pipeline.Add(src, convert, resample, encoder);
        if (!src.Link(convert) || !convert.Link(resample) || !resample.Link(encoder))
        {
            throw new InvalidOperationException("Failed to link appsrc → audioconvert → resample → encoder.");
        }

        var (appsink, bus) = AttachStreamSink(pipeline, encoder);

        // The pump reads PCM (synthesising it) and feeds appsrc on its own task; the main loop drains encoded
        // buffers to the response. Cancelling the pump before tearing the pipeline down avoids pushing into a
        // disposed appsrc.
        using var pumpCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        pipeline.SetState(State.Playing);

        // Task.Run, not a bare call: reading PCM completes synchronously (a MemoryStream, or the retro
        // provider's on-demand synthesis), so pushing must run on its own thread — otherwise the pump would
        // fill the pipeline and block on PushBuffer before the drain loop below ever starts pulling, and the
        // two would deadlock.
        var pump = Task.Run(() => PushPcmAsync(src, pcm, pumpCts.Token), CancellationToken.None);
        try
        {
            await DrainToStreamAsync(appsink, bus, output, cancellationToken);
        }
        finally
        {
            await pumpCts.CancelAsync();
            try
            {
                await pump;
            }
            catch (OperationCanceledException)
            {
                // The pump was cancelled as part of teardown — expected.
            }

            pipeline.SetState(State.Null);
            bus.Release();
            appsink.Dispose();
            src.Dispose();
            pipeline.Destroy();
        }
    }

    // Adds the pull sink both streaming paths share and returns it with the pipeline's bus. appsink lets us
    // pull each encoded buffer as it is produced and forward it to the response. Drop is false — we must never
    // discard encoded audio — and MaxBuffers gives a little backpressure so a slow client throttles the
    // pipeline instead of buffering the whole track in memory.
    private static (AppSink Sink, Bus Bus) AttachStreamSink(Pipeline pipeline, Element encoder)
    {
        var appsink = new AppSink("sink")
        {
            Sync = false,
            EmitSignals = false,
            Drop = false,
            MaxBuffers = 8
        };
        pipeline.Add(appsink);

        if (!encoder.Link(appsink))
        {
            throw new InvalidOperationException("Failed to link encoder → appsink.");
        }

        return (appsink, pipeline.Bus);
    }

    // Pulls encoded buffers from the sink and writes them to the output until EOS. Pull the next buffer first;
    // only when the sink yields nothing do we consult the bus. That ordering guarantees we have drained every
    // buffer before we act on EOS — a buffer is pullable before EOS is posted — so the stream is never
    // truncated.
    private async Task DrainToStreamAsync(
        AppSink appsink, Bus bus, Stream output, CancellationToken cancellationToken)
    {
        var stall = NewStallGuard();

        while (!cancellationToken.IsCancellationRequested)
        {
            var sample = appsink.TryPullSample(Constants.SECOND / 10);
            if (sample is not null)
            {
                using (sample)
                {
                    await WriteSampleAsync(sample, output, cancellationToken);
                }

                // Marked after the write, not before: a client slow to accept the bytes is the pipeline's
                // problem to throttle, not evidence that the pipeline has stopped producing.
                stall.Progressed();
                continue;
            }

            using var msg = bus.TimedPopFiltered(0, MessageType.Eos | MessageType.Error);
            if (msg is null)
            {
                if (stall.HasStalled)
                {
                    logger.LogError(
                        "GStreamer stream-encode produced nothing for {Patience} and posted neither "
                        + "end-of-stream nor an error — giving up on it", stall.Patience);
                    throw new TimeoutException(
                        $"The stream-encode pipeline produced nothing for {stall.Patience}.");
                }

                continue; // still encoding — the sink just had nothing ready this interval.
            }

            if (msg.Type == MessageType.Eos)
            {
                break;
            }

            msg.ParseError(out var err, out var debug);
            logger.LogError("GStreamer stream-encode error: {Error} [{Debug}]", err.Message, debug);
            throw new InvalidOperationException($"GStreamer encode error: {err.Message}");
        }

        cancellationToken.ThrowIfCancellationRequested();
    }

    // Reads PCM in chunks (each read synthesises the next chunk) and pushes it into appsrc, signalling
    // end-of-stream when the source is exhausted. Block=true on the appsrc makes a full queue stall this push,
    // which stalls the read, which stalls the synthesis — the backpressure that keeps a fast synthesiser from
    // running the whole tune ahead of a slow client.
    private static async Task PushPcmAsync(AppSrc src, Stream pcm, CancellationToken cancellationToken)
    {
        var buffer = new byte[16384];
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var read = await pcm.ReadAsync(buffer, cancellationToken);
                if (read == 0)
                {
                    break;
                }

                var gstBuffer = new Buffer(null, (ulong)read, AllocationParams.Zero);
                gstBuffer.Fill(0, read == buffer.Length ? buffer : buffer[..read]);
                if (src.PushBuffer(gstBuffer) != FlowReturn.Ok)
                {
                    break;
                }
            }
        }
        finally
        {
            src.EndOfStream();
        }
    }

    private static async Task WriteSampleAsync(Sample sample, Stream output, CancellationToken cancellationToken)
    {
        var buffer = sample.Buffer;
        if (buffer is null || !buffer.Map(out var mapInfo, MapFlags.Read))
        {
            return;
        }

        try
        {
            await output.WriteAsync(mapInfo.Data.AsMemory(), cancellationToken);
        }
        finally
        {
            buffer.Unmap(mapInfo);
        }
    }

    // Builds the shared front of the pipeline — filesrc → decodebin → audioconvert → audioresample → encoder —
    // and returns it with the encoder as the tail for the caller to attach its own sink (filesink for a file,
    // appsink for a live stream).
    private (Pipeline Pipeline, Element Encoder) BuildFrontEnd(
        string inputPath, EncodingProfileItem profile, string pipelineName, bool streaming, int maxBitRateKbps)
    {
        var pipeline = new Pipeline(pipelineName);

        var src = Make("filesrc");
        src["location"] = inputPath;
        var decode = Make("decodebin");
        var convert = Make("audioconvert");
        var resample = Make("audioresample");
        var encoder = BuildEncoder(profile, streaming, maxBitRateKbps);

        pipeline.Add(src, decode, convert, resample, encoder);

        if (!src.Link(decode))
        {
            throw new InvalidOperationException("Failed to link filesrc → decodebin.");
        }

        // decodebin exposes its output pad only once it has detected the stream, so link it on pad-added
        // (the proven pattern used by the track-splitter / preview pipelines).
        decode.PadAdded += (_, args) =>
        {
            var pad = args.NewPad;
            var caps = pad.CurrentCaps ?? pad.QueryCaps(null);
            if (!caps.GetStructure(0).Name.StartsWith("audio/"))
            {
                return;
            }

            var sinkPad = convert.GetStaticPad("sink");
            if (sinkPad is not null && !sinkPad.IsLinked)
            {
                pad.Link(sinkPad);
            }
        };

        if (!convert.Link(resample) || !resample.Link(encoder))
        {
            throw new InvalidOperationException("Failed to link audioconvert → resample → encoder.");
        }

        return (pipeline, encoder);
    }

    // One per pump, not one per encoder: the patience is measured from the start of the run being pumped.
    private PipelineStallGuard NewStallGuard() =>
        new(stallPatience ?? DefaultStallPatience, clock ?? TimeProvider.System);

    private static Element Make(string factory) =>
        ElementFactory.Make(factory, factory)
        ?? throw new InvalidOperationException($"GStreamer element '{factory}' not found.");

    // No wavenc fallback. It was lossless, but it silently handed someone a WAV when they asked for MP3 —
    // and since the file name comes from IEncodingProfileService.FileExtensionFor, which now refuses the same
    // case, a substitution here could only produce bytes that disagree with their own extension. Failing is
    // visible: the workflow faults and says why, which is what the engine is for.
    private Element BuildEncoder(EncodingProfileItem profile, bool streaming, int maxBitRateKbps)
    {
        var descriptor = formatDescriptors.FirstOrDefault(d => d.Format == profile.Format)
                         ?? throw new InvalidOperationException(
                             $"No encoding format descriptor is registered for {profile.Format}.");

        if (!streaming)
        {
            return descriptor.BuildGStreamerEncoder(profile.Data);
        }

        // A streaming client's maxBitRate caps the encoder's rate; ClampStreamingBitrate is a no-op at 0.
        var data = descriptor.ClampStreamingBitrate(profile.Data, maxBitRateKbps);
        return descriptor.BuildStreamingGStreamerEncoder(data);
    }
}