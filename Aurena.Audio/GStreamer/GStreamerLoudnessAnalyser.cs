// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Streaming;
using Gst;
using Gst.App;
using Microsoft.Extensions.Logging;
using Buffer = Gst.Buffer;
using Constants = Gst.Constants;
using Stream = System.IO.Stream;
using Task = System.Threading.Tasks.Task;
using Value = GLib.Value;

namespace Aurena.Audio.GStreamer;

// Measures a track's loudness by decoding and analysing its audio with GStreamer's rganalysis element —
// the same element ReplayGain taggers use, so a deep-analysed track gets the gain/peak it would have
// carried as a REPLAYGAIN_* tag. Two front ends feed the same rganalysis → fakesink tail:
//
//     filesrc → decodebin → audioconvert → audioresample → rganalysis → fakesink   (a decodable file)
//     appsrc  →             audioconvert → audioresample → rganalysis → fakesink   (raw PCM we push)
//
// The PCM path is for audio GStreamer cannot decode — a retro tune synthesised on the fly, delivered as a
// PcmStream by an IDecodableSourceProvider. rganalysis posts the track gain and peak as a tag message at
// end-of-stream. A source that won't decode/produce audio posts an error (or no gain) instead → we return
// null so the caller records a terminal Failed rather than retrying it.
internal sealed class GStreamerLoudnessAnalyser : ILoudnessAnalyser
{
    // ReplayGain track/peak tag keys rganalysis emits (Gst.TagList is keyed by these strings).
    private const string TrackGainTag = "replaygain-track-gain";
    private const string TrackPeakTag = "replaygain-track-peak";

    // rganalysis produces standard ReplayGain gains, which target the RG2 -18 LUFS reference. We keep the
    // record's LUFS fields on that reference (loudness = reference - gain) so a deep-analysed measurement is
    // directly comparable with a tag-derived one.
    private const double ReferenceLufs = -18.0;

    private readonly ILogger<GStreamerLoudnessAnalyser> _logger;

    public GStreamerLoudnessAnalyser(GStreamerRuntime runtime, ILogger<GStreamerLoudnessAnalyser> logger)
    {
        // Depending on the runtime guarantees GStreamer is initialised (its constructor calls
        // Application.Init and does the platform runtime-path setup) before we build a pipeline.
        _ = runtime;
        _logger = logger;
    }

    public Task<LoudnessMeasurement?> AnalyseFileAsync(string filePath, CancellationToken cancellationToken)
        => Task.Run(() =>
        {
            var pipeline = BuildFilePipeline(filePath);
            var bus = pipeline.Bus;

            pipeline.SetState(State.Playing);
            try
            {
                return DrainToMeasurement(bus, filePath, cancellationToken);
            }
            finally
            {
                pipeline.SetState(State.Null);
                bus.Dispose();
                pipeline.Dispose();
            }
        }, CancellationToken.None);

    public Task<LoudnessMeasurement?> AnalysePcmAsync(PcmStream stream, CancellationToken cancellationToken)
        => Task.Run(async () =>
        {
            var (pipeline, src) = BuildPcmPipeline(stream.SampleRate, stream.Channels);
            var bus = pipeline.Bus;

            // The pump reads (synthesises) PCM and feeds appsrc on its own thread; the drain loop below blocks
            // on the bus until rganalysis posts its result. Block=true on the appsrc gives backpressure so the
            // synthesis never runs the whole tune ahead of the analyser. Cancel the pump before tearing the
            // pipeline down so it never pushes into a disposed appsrc.
            using var pumpCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            pipeline.SetState(State.Playing);
            var pump = Task.Run(() => PushPcmAsync(src, stream.Pcm, pumpCts.Token), CancellationToken.None);
            try
            {
                return DrainToMeasurement(bus, "pcm-stream", cancellationToken);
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
                catch (PcmStreamStalledException ex)
                {
                    // Expected: the synthesiser wedged, so the PCM stream stalled. The drain above has already
                    // decided this measurement (null → the caller records the track Failed, a red Scan row), so
                    // this is just teardown noise for a broken track — a concise warning, not a stack-traced
                    // fault. It still MUST be observed here: left unawaited on the pump's pool thread it is an
                    // unobserved exception that fail-fasts the whole app (see the 2026-08-06 crash).
                    _logger.LogWarning("Loudness analysis skipped a stalled track ('{Source}'): {Reason}",
                        "pcm-stream", ex.Message);
                }
                catch (Exception ex)
                {
                    // Any other pump fault during teardown is unexpected — keep the full stack. Observing it
                    // here is what stops it fail-fasting the app off the pump's pool thread.
                    _logger.LogWarning(ex, "Loudness PCM pump faulted during teardown for '{Source}'", "pcm-stream");
                }

                pipeline.SetState(State.Null);
                bus.Dispose();
                src.Dispose();
                pipeline.Dispose();
            }
        }, CancellationToken.None);

    // Pumps the bus until rganalysis has posted its ReplayGain tag and the stream reaches EOS, then builds the
    // measurement. Shared by both front ends — they differ only in how audio reaches rganalysis. Returns null
    // (the caller records Failed) on a decode/produce error or a stream that yields no usable gain.
    private LoudnessMeasurement? DrainToMeasurement(Bus bus, string description, CancellationToken cancellationToken)
    {
        double? gain = null;
        double? peak = null;

        while (!cancellationToken.IsCancellationRequested)
        {
            var msg = bus.TimedPopFiltered(
                Constants.SECOND / 2, MessageType.Tag | MessageType.Eos | MessageType.Error);
            if (msg is null)
            {
                continue;
            }

            using (msg)
            {
                if (msg.Type == MessageType.Tag)
                {
                    ReadReplayGainTags(msg, ref gain, ref peak);
                    continue;
                }

                if (msg.Type == MessageType.Error)
                {
                    msg.ParseError(out var err, out var debug);
                    _logger.LogWarning(
                        "Loudness analysis failed for '{Source}': {Error} [{Debug}]",
                        description, err.Message, debug);
                    return null;
                }

                break; // Eos — analysis complete.
            }
        }

        cancellationToken.ThrowIfCancellationRequested();

        // No gain tag means rganalysis produced nothing usable (e.g. an empty stream) — treat it as an
        // un-analysable source rather than inventing a measurement.
        if (gain is not { } trackGain)
        {
            _logger.LogWarning("Loudness analysis produced no ReplayGain result for '{Source}'", description);
            return null;
        }

        return new LoudnessMeasurement(trackGain, peak ?? 1.0, ReferenceLufs - trackGain, ReferenceLufs);
    }

    private static void ReadReplayGainTags(Message message, ref double? gain, ref double? peak)
    {
        using var tags = message.ParseTag();
        if (tags.GetDouble(TrackGainTag, out var g))
        {
            gain = g;
        }

        if (tags.GetDouble(TrackPeakTag, out var p))
        {
            peak = p;
        }
    }

    // Reads PCM in chunks (each read synthesises the next chunk) and pushes it into appsrc, signalling
    // end-of-stream when the source is exhausted — the same pump the streaming encoder uses. Block=true on the
    // appsrc makes a full queue stall this push, which stalls the read, which stalls the synthesis.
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

    private static Pipeline BuildFilePipeline(string filePath)
    {
        var pipeline = new Pipeline("loudness-analyse");

        var src = Make("filesrc");
        src["location"] = filePath;
        var decode = Make("decodebin");
        var convert = Make("audioconvert");
        var resample = Make("audioresample");
        var analyse = Make("rganalysis");
        var sink = Make("fakesink");

        pipeline.Add(src, decode, convert, resample, analyse, sink);

        if (!src.Link(decode))
        {
            throw new InvalidOperationException("Failed to link filesrc → decodebin.");
        }

        // decodebin exposes its audio pad only once it has detected the stream (the same pad-added pattern
        // the encoder uses), so link it then.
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

        if (!convert.Link(resample) || !resample.Link(analyse) || !analyse.Link(sink))
        {
            throw new InvalidOperationException("Failed to link audioconvert → resample → rganalysis → fakesink.");
        }

        return pipeline;
    }

    // The PCM front end: an appsrc we push raw interleaved S16LE into, mirroring the streaming encoder's PCM
    // source, then the same audioconvert → resample → rganalysis → fakesink tail.
    private static (Pipeline Pipeline, AppSrc Source) BuildPcmPipeline(int sampleRate, int channels)
    {
        var pipeline = new Pipeline("loudness-analyse-pcm");

        var src = new AppSrc("src")
        {
            Caps = Caps.FromString(
                $"audio/x-raw,format=S16LE,layout=interleaved,rate={sampleRate},channels={channels}"),
            Block = true
        };
        src.SetProperty("format", new Value(Format.Time));
        var convert = Make("audioconvert");
        var resample = Make("audioresample");
        var analyse = Make("rganalysis");
        var sink = Make("fakesink");

        pipeline.Add(src, convert, resample, analyse, sink);

        if (!src.Link(convert) || !convert.Link(resample) || !resample.Link(analyse) || !analyse.Link(sink))
        {
            throw new InvalidOperationException(
                "Failed to link appsrc → audioconvert → resample → rganalysis → fakesink.");
        }

        return (pipeline, src);
    }

    private static Element Make(string factory)
        => ElementFactory.Make(factory, factory)
           ?? throw new InvalidOperationException($"GStreamer element '{factory}' not found.");
}