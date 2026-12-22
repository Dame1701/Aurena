// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio.GStreamer.Native;
using Aurena.Core;
using Aurena.Core.Streaming;
using Microsoft.Extensions.Logging;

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
    // ReplayGain track/peak tag keys rganalysis emits (a GStreamer tag list is keyed by these strings).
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
            using var pipeline = BuildFilePipeline(filePath);

            pipeline.SetState(GstState.Playing);
            return DrainToMeasurement(pipeline.Bus, filePath, cancellationToken);
        }, CancellationToken.None);

    public Task<LoudnessMeasurement?> AnalysePcmAsync(PcmStream stream, CancellationToken cancellationToken)
        => Task.Run(async () =>
        {
            using var pipeline = BuildPcmPipeline(stream.SampleRate, stream.Channels, out var src);

            // The pump reads (synthesises) PCM and feeds appsrc on its own thread; the drain loop below blocks
            // on the bus until rganalysis posts its result. Block=true on the appsrc gives backpressure so the
            // synthesis never runs the whole tune ahead of the analyser. The pump finishes before the pipeline
            // is disposed, so it never pushes into a released appsrc.
            using var pumpCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            pipeline.SetState(GstState.Playing);
            var pump = Task.Run(() => src.PumpAsync(stream.Pcm, pumpCts.Token), CancellationToken.None);
            try
            {
                return DrainToMeasurement(pipeline.Bus, "pcm-stream", cancellationToken);
            }
            finally
            {
                await pumpCts.CancelAsync();

                // A pump blocked on a full appsrc queue never sees the cancellation, and a pipeline that has
                // failed never drains the queue. Stopping the pipeline flushes appsrc, which wakes the push.
                pipeline.SetState(GstState.Null);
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
            }
        }, CancellationToken.None);

    // Pumps the bus until rganalysis has posted its ReplayGain tag and the stream reaches EOS, then builds the
    // measurement. Shared by both front ends — they differ only in how audio reaches rganalysis. Returns null
    // (the caller records Failed) on a decode/produce error or a stream that yields no usable gain.
    private LoudnessMeasurement? DrainToMeasurement(GstBus bus, string description, CancellationToken cancellationToken)
    {
        double? gain = null;
        double? peak = null;

        while (!cancellationToken.IsCancellationRequested)
        {
            var msg = bus.TimedPop(
                TimeSpan.FromSeconds(0.5), GstMessageType.Tag | GstMessageType.Eos | GstMessageType.Error);
            if (msg is null)
            {
                continue;
            }

            using (msg)
            {
                if (msg.Type == GstMessageType.Tag)
                {
                    ReadReplayGainTags(msg, ref gain, ref peak);
                    continue;
                }

                if (msg.Type == GstMessageType.Error)
                {
                    var error = msg.ParseError(out var debug);
                    _logger.LogWarning(
                        "Loudness analysis failed for '{Source}': {Error} [{Debug}]",
                        description, error, debug);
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

    private static void ReadReplayGainTags(GstMessage message, ref double? gain, ref double? peak)
    {
        using var tags = message.ParseTag();
        if (tags.TryGetDouble(TrackGainTag, out var g))
        {
            gain = g;
        }

        if (tags.TryGetDouble(TrackPeakTag, out var p))
        {
            peak = p;
        }
    }

    private static GstPipeline BuildFilePipeline(string filePath)
    {
        var pipeline = GstPipeline.Create("loudness-analyse");

        var src = pipeline.Add("filesrc");
        src.SetText("location", filePath);
        var decode = pipeline.Add("decodebin");
        var convert = pipeline.Add("audioconvert");
        var resample = pipeline.Add("audioresample");
        var analyse = pipeline.Add("rganalysis");
        var sink = pipeline.Add("fakesink");

        // decodebin exposes its audio pad only once it has detected the stream, so link it then.
        src.Link(decode);
        decode.LinkAudioPadsTo(convert);
        convert.Link(resample);
        resample.Link(analyse);
        analyse.Link(sink);

        return pipeline;
    }

    // The PCM front end: an appsrc we push raw interleaved S16LE into, mirroring the streaming encoder's PCM
    // source, then the same audioconvert → resample → rganalysis → fakesink tail.
    private static GstPipeline BuildPcmPipeline(int sampleRate, int channels, out GstAppSrc source)
    {
        var pipeline = GstPipeline.Create("loudness-analyse-pcm");

        var src = pipeline.Add("appsrc", "src");
        src["caps"] = $"audio/x-raw,format=S16LE,layout=interleaved,rate={sampleRate},channels={channels}";
        src["block"] = true;
        src["format"] = "time";
        var convert = pipeline.Add("audioconvert");
        var resample = pipeline.Add("audioresample");
        var analyse = pipeline.Add("rganalysis");
        var sink = pipeline.Add("fakesink");

        src.Link(convert);
        convert.Link(resample);
        resample.Link(analyse);
        analyse.Link(sink);

        source = new GstAppSrc(src);
        return pipeline;
    }
}
