// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using AudioTransformation.Plugin.TrackSplitter;
using Aurena.Audio.GStreamer;
using Aurena.Audio.GStreamer.Native;
using Microsoft.Extensions.Logging;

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
    GStreamerRuntime runtime,
    IEnumerable<IEncodingFormatDescriptor> formatDescriptors,
    ILogger<GStreamerAudioEncoder> logger,
    TimeProvider? clock = null,
    TimeSpan? stallPatience = null) : IAudioEncoder
{
    // Taking the runtime is what guarantees GStreamer is initialised before any pipeline is built here.
    private readonly GStreamerRuntime _runtime = runtime;

    private readonly EncodingFormats _formats = new(formatDescriptors);

    public async Task EncodeAsync(
        string inputPath,
        string outputPath,
        EncodingProfileItem profile,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        await Task.Run(async () =>
        {
            using var pipeline = BuildFrontEnd(inputPath, profile, "encode", false, 0, out var encoder);
            var sink = pipeline.Add("filesink");
            sink.SetText("location", outputPath);
            encoder.Link(sink);

            pipeline.SetState(GstState.Playing);
            long totalNs = -1;

            // Position is the evidence the pipeline is still encoding, and is asked for whether or not
            // the duration is known: the duration only turns a position into a fraction to report, and
            // tying the one to the other would give up on a file whose length decodebin cannot state
            // even while it encoded perfectly well.
            var reachedEnd = await PipelinePump.RunAsync(
                pipeline.Bus, NewStallGuard(), logger, "encode", cancellationToken,
                onQuiet: PipelinePump.WatchPosition(pipeline, pos =>
                {
                    if (totalNs <= 0)
                    {
                        totalNs = pipeline.QueryDuration() ?? 0;
                    }

                    if (totalNs > 0)
                    {
                        progress?.Report(Math.Clamp((double)pos / totalNs, 0, 0.99));
                    }
                }));

            if (reachedEnd)
            {
                progress?.Report(1.0);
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
        using var pipeline = BuildFrontEnd(inputPath, profile, "encode-stream", true, maxBitRateKbps, out var encoder);
        var appsink = AttachStreamSink(pipeline, encoder);

        pipeline.SetState(GstState.Playing);
        await DrainToStreamAsync(appsink, pipeline.Bus, output, cancellationToken);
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
        // appsrc → audioconvert → resample → encoder: the same tail as the file path, but fed raw PCM we push
        // rather than a decoded file. Block gives backpressure (a full queue stalls the pusher, which stalls
        // the synthesis reading the PCM stream), so a slow client throttles the tune instead of racing ahead.
        using var pipeline = GstPipeline.Create("encode-pcm-stream");
        var src = pipeline.Add("appsrc", "src");
        src["caps"] = $"audio/x-raw,format=S16LE,layout=interleaved,rate={sampleRate},channels={channels}";
        src["block"] = true;
        src["format"] = "time";
        var convert = pipeline.Add("audioconvert");
        var resample = pipeline.Add("audioresample");
        var encoder = pipeline.Add(BuildEncoder(profile, true, maxBitRateKbps));

        src.Link(convert);
        convert.Link(resample);
        resample.Link(encoder);

        var appsink = AttachStreamSink(pipeline, encoder);

        // The pump reads PCM (synthesising it) and feeds appsrc on its own task; the main loop drains encoded
        // buffers to the response. Cancelling the pump and waiting for it before the pipeline is disposed
        // avoids pushing into a released appsrc.
        using var pumpCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        pipeline.SetState(GstState.Playing);

        // Task.Run, not a bare call: reading PCM completes synchronously (a MemoryStream, or the retro
        // provider's on-demand synthesis), so pushing must run on its own thread — otherwise the pump would
        // fill the pipeline and block on PushBuffer before the drain loop below ever starts pulling, and the
        // two would deadlock.
        var pump = Task.Run(() => new GstAppSrc(src).PumpAsync(pcm, pumpCts.Token), CancellationToken.None);
        try
        {
            await DrainToStreamAsync(appsink, pipeline.Bus, output, cancellationToken);
        }
        finally
        {
            await pumpCts.CancelAsync();

            // A pump blocked on a full appsrc queue never sees the cancellation, and a pipeline that has failed
            // never drains the queue. Stopping the pipeline flushes appsrc, which wakes the push.
            pipeline.SetState(GstState.Null);
            try
            {
                await pump;
            }
            catch (OperationCanceledException)
            {
                // The pump was cancelled as part of teardown — expected.
            }
        }
    }

    // Adds the pull sink both streaming paths share. appsink lets us pull each encoded buffer as it is
    // produced and forward it to the response. Drop is false — we must never discard encoded audio — and
    // max-buffers gives a little backpressure so a slow client throttles the pipeline instead of buffering
    // the whole track in memory.
    private static GstAppSink AttachStreamSink(GstPipeline pipeline, GstElement encoder)
    {
        var appsink = pipeline.Add("appsink", "sink");
        appsink["sync"] = false;
        appsink["emit-signals"] = false;
        appsink["drop"] = false;
        appsink["max-buffers"] = 8u;
        encoder.Link(appsink);

        return new GstAppSink(appsink);
    }

    // Pulls encoded buffers from the sink and writes them to the output until EOS. Pull the next buffer first;
    // only when the sink yields nothing do we consult the bus. That ordering guarantees we have drained every
    // buffer before we act on EOS — a buffer is pullable before EOS is posted — so the stream is never
    // truncated.
    private async Task DrainToStreamAsync(
        GstAppSink appsink, GstBus bus, Stream output, CancellationToken cancellationToken)
    {
        await PipelinePump.RunAsync(
            bus, NewStallGuard(), logger, "stream-encode", cancellationToken,
            drain: async () =>
            {
                using var sample = appsink.TryPullSample(TimeSpan.FromSeconds(0.1));
                if (sample is null)
                {
                    return false;
                }

                await output.WriteAsync(sample.ToArray(), cancellationToken);
                return true;
            });

        cancellationToken.ThrowIfCancellationRequested();
    }

    // Builds the shared front of the pipeline — filesrc → decodebin → audioconvert → audioresample → encoder —
    // and returns it with the encoder as the tail for the caller to attach its own sink (filesink for a file,
    // appsink for a live stream).
    private GstPipeline BuildFrontEnd(
        string inputPath, EncodingProfileItem profile, string pipelineName, bool streaming, int maxBitRateKbps,
        out GstElement encoder)
    {
        var pipeline = GstPipeline.Create(pipelineName);
        try
        {
            var src = pipeline.Add("filesrc");
            src.SetText("location", inputPath);
            var decode = pipeline.Add("decodebin");
            var convert = pipeline.Add("audioconvert");
            var resample = pipeline.Add("audioresample");
            encoder = pipeline.Add(BuildEncoder(profile, streaming, maxBitRateKbps));

            src.Link(decode);

            // decodebin exposes its output pad only once it has detected the stream, so link it on pad-added.
            decode.LinkAudioPadsTo(convert);

            convert.Link(resample);
            resample.Link(encoder);

            return pipeline;
        }
        catch
        {
            pipeline.Dispose();
            throw;
        }
    }

    // One per pump, not one per encoder: the patience is measured from the start of the run being pumped.
    private PipelineStallGuard NewStallGuard() => PipelineStallGuard.Start(stallPatience, clock);

    // No wavenc fallback. It was lossless, but it silently handed someone a WAV when they asked for MP3 —
    // and since the file name comes from IEncodingProfileService.FileExtensionFor, which now refuses the same
    // case, a substitution here could only produce bytes that disagree with their own extension. Failing is
    // visible: the workflow faults and says why, which is what the engine is for.
    private GstElement BuildEncoder(EncodingProfileItem profile, bool streaming, int maxBitRateKbps)
    {
        var descriptor = _formats.For(profile.Format);

        if (!streaming)
        {
            return descriptor.BuildGStreamerEncoder(profile.Data);
        }

        // A streaming client's maxBitRate caps the encoder's rate; ClampStreamingBitrate is a no-op at 0.
        var data = descriptor.ClampStreamingBitrate(profile.Data, maxBitRateKbps);
        return descriptor.BuildStreamingGStreamerEncoder(data);
    }
}