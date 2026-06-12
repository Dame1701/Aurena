// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Runtime.InteropServices;
using Gst;
using Gst.App;
using Constants = Gst.Constants;
using Task = System.Threading.Tasks.Task;

namespace AudioTransformation.Plugin.TrackSplitter.Services;

/// <summary>
///     Detects silence regions in an audio file by decoding to raw F32LE audio and
///     computing RMS over 100 ms windows via AppSink — avoids the level element's
///     GST_TYPE_ARRAY marshalling issues in gstreamer-sharp.
///     Pass 1 (optional): converts the source to WAV for accurate seeking.
///     Pass 2: computes RMS per window and locates silence regions.
/// </summary>
internal class SilenceDetectionService
{
    // The capsfilter forces decoded audio to mono F32LE at this rate; SilenceAnalyzer derives its
    // 100 ms (silence) and 10 ms (waveform) window sizes from it.
    private const int SampleRate = 44100;

    public async Task<(List<TimeSpan> SplitPoints, TimeSpan ActualDuration, float[] WaveformPeaks)>
        DetectSplitPointsAsync(
            string filePath,
            double thresholdDb,
            TimeSpan minimumSilenceDuration,
            TimeSpan minimumTrackDuration,
            bool preConvertToWav,
            IProgress<double>? progress,
            CancellationToken cancellationToken)
    {
        var workingFile = filePath;

        if (preConvertToWav)
        {
            workingFile = await ConvertToWavAsync(filePath, cancellationToken);
        }

        try
        {
            var result = await DetectSilenceAsync(
                workingFile, thresholdDb, minimumSilenceDuration, progress, cancellationToken);

            var filteredSplits = SilenceAnalyzer.ApplyMinTrackDuration(
                result.SplitPoints, result.ActualDuration, minimumTrackDuration);

            return (filteredSplits, result.ActualDuration, result.WaveformPeaks);
        }
        finally
        {
            if (preConvertToWav && workingFile != filePath && File.Exists(workingFile))
            {
                File.Delete(workingFile);
            }
        }
    }

    // ─── Pass 1 — optional pre-convert to WAV ────────────────────────────────

    private static async Task<string> ConvertToWavAsync(
        string filePath,
        CancellationToken cancellationToken)
    {
        GStreamerInit.EnsureInitialized();

        var outputPath = Path.Combine(Path.GetTempPath(), $"audora_presplit_{Guid.NewGuid():N}.wav");

        var pipeline = BuildParsedPipeline(
            $"filesrc location={QuotePath(filePath)} ! decodebin ! audioconvert ! audioresample ! wavenc ! filesink location={QuotePath(outputPath)}");

        await RunToEosAsync(pipeline, null, 0, 0, cancellationToken);

        return outputPath;
    }

    // ─── Pass 2 — silence detection via AppSink + managed RMS ────────────────

    private static async Task<(List<TimeSpan> SplitPoints, TimeSpan ActualDuration, float[] WaveformPeaks)>
        DetectSilenceAsync(
            string filePath,
            double thresholdDb,
            TimeSpan minimumSilenceDuration,
            IProgress<double>? progress,
            CancellationToken cancellationToken)
    {
        GStreamerInit.EnsureInitialized();

        // Build the pipeline manually so we hold a typed AppSink reference —
        // Parse.Launch + GetByName returns Gst.Element which can't be cast to AppSink.
        var src = ElementFactory.Make("filesrc", "src")
                  ?? throw new InvalidOperationException("GStreamer element 'filesrc' not found.");
        var decodebin = ElementFactory.Make("decodebin", "decodebin")
                        ?? throw new InvalidOperationException("GStreamer element 'decodebin' not found.");
        var convert = ElementFactory.Make("audioconvert", "convert")
                      ?? throw new InvalidOperationException("GStreamer element 'audioconvert' not found.");
        var resample = ElementFactory.Make("audioresample", "resample")
                       ?? throw new InvalidOperationException("GStreamer element 'audioresample' not found.");
        var capsFilter = ElementFactory.Make("capsfilter", "caps")
                         ?? throw new InvalidOperationException("GStreamer element 'capsfilter' not found.");
        var appsink = new AppSink("sink");

        src["location"] = filePath;
        capsFilter["caps"] = Caps.FromString($"audio/x-raw,format=F32LE,channels=1,rate={SampleRate}");
        appsink.MaxBuffers = 4;
        appsink.Drop = false;
        appsink.Sync = false;
        appsink.EmitSignals = false;

        var pipeline = new Pipeline("silence-detect");
        pipeline.Add(src, decodebin, convert, resample, capsFilter, appsink);
        src.Link(decodebin);
        // decodebin uses dynamic pads — link to audioconvert when a pad appears
        // Store handler so it can be removed in finally to avoid a delegate/element leak.
        PadAddedHandler padAddedHandler = (_, args) =>
        {
            var pad = args.NewPad;
            var caps = pad.CurrentCaps ?? pad.QueryCaps(null);
            var structure = caps.GetStructure(0);
            if (!structure.Name.StartsWith("audio/"))
            {
                return;
            }

            var sinkPad = convert.GetStaticPad("sink");
            if (sinkPad is not null && !sinkPad.IsLinked)
            {
                pad.Link(sinkPad);
            }
        };
        decodebin.PadAdded += padAddedHandler;
        convert.Link(resample);
        resample.Link(capsFilter);
        capsFilter.Link(appsink);

        return await Task.Run(() =>
        {
            var analyzer = new SilenceAnalyzer(SampleRate, thresholdDb, minimumSilenceDuration);
            var totalDuration = TimeSpan.Zero;

            var bus = pipeline.Bus;
            pipeline.SetState(State.Playing);

            // Wait briefly for decodebin to pre-roll before querying duration
            for (var attempt = 0; attempt < 20 && totalDuration == TimeSpan.Zero; attempt++)
            {
                Thread.Sleep(50);
                if (pipeline.QueryDuration(Format.Time, out var dur) && dur > 0)
                {
                    totalDuration = TimeSpan.FromTicks(dur / 100); // ns → ticks (100 ns each)
                }
            }

            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    // Check bus for EOS/error (non-blocking)
                    var msg = bus.TimedPopFiltered(0, MessageType.Eos | MessageType.Error);
                    if (msg is not null)
                    {
                        if (msg.Type == MessageType.Eos)
                        {
                            analyzer.OnEndOfStream(totalDuration);
                            break;
                        }

                        if (msg.Type == MessageType.Error)
                        {
                            msg.ParseError(out var err, out _);
                            throw new InvalidOperationException($"GStreamer error: {err.Message}");
                        }
                    }

                    // Pull a sample from appsink (100 ms timeout)
                    var sample = appsink.TryPullSample(Constants.SECOND / 10);
                    if (sample is null)
                    {
                        continue;
                    }

                    using (sample)
                    {
                        var buffer = sample.Buffer;
                        if (buffer is null)
                        {
                            continue;
                        }

                        if (!buffer.Map(out var mapInfo, MapFlags.Read))
                        {
                            continue;
                        }

                        try
                        {
                            var bytes = mapInfo.Data;
                            var floatCount = bytes.Length / 4;
                            analyzer.Process(MemoryMarshal.Cast<byte, float>(bytes.AsSpan(0, floatCount * 4)));

                            if (totalDuration > TimeSpan.Zero)
                            {
                                progress?.Report(Math.Min(
                                    analyzer.Position.TotalSeconds / totalDuration.TotalSeconds, 1.0));
                            }
                        }
                        finally
                        {
                            buffer.Unmap(mapInfo);
                        }
                    }
                }
            }
            finally
            {
                decodebin.PadAdded -= padAddedHandler;
                pipeline.SetState(State.Null);
                bus.Dispose();
                // Dispose child elements explicitly so native resources are freed
                // promptly rather than waiting for the GC finalizer queue.
                appsink.Dispose();
                capsFilter.Dispose();
                resample.Dispose();
                convert.Dispose();
                decodebin.Dispose();
                src.Dispose();
                pipeline.Dispose();
            }

            return (analyzer.SplitPoints.ToList(), totalDuration, analyzer.WaveformPeaks);
        }, cancellationToken);
    }

    // ─── Shared pipeline helpers ──────────────────────────────────────────────

    private static Pipeline BuildParsedPipeline(string description)
    {
        return Parse.Launch(description) as Pipeline
               ?? throw new InvalidOperationException($"Failed to build pipeline: {description}");
    }

    private static string QuotePath(string path)
    {
        return $"\"{path.Replace("\\", "\\\\").Replace("\"", "\\\"")}\"";
    }

    private static async Task RunToEosAsync(
        Pipeline pipeline,
        IProgress<double>? progress,
        long startNs,
        long totalNs,
        CancellationToken cancellationToken)
    {
        await Task.Run(() =>
        {
            var bus = pipeline.Bus;
            pipeline.SetState(State.Playing);

            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    var msg = bus.TimedPopFiltered(Constants.SECOND / 2, MessageType.Eos | MessageType.Error);
                    if (msg is null)
                    {
                        if (totalNs > 0 && pipeline.QueryPosition(Format.Time, out var pos))
                        {
                            progress?.Report(Math.Clamp((double)(pos - startNs) / totalNs, 0, 1));
                        }

                        continue;
                    }

                    if (msg.Type == MessageType.Eos)
                    {
                        break;
                    }

                    if (msg.Type == MessageType.Error)
                    {
                        msg.ParseError(out var err, out var debug);
                        throw new InvalidOperationException($"GStreamer error: {err.Message} [{debug}]");
                    }
                }
            }
            finally
            {
                pipeline.SetState(State.Null);
                bus.Dispose();
                pipeline.Dispose();
            }
        }, cancellationToken);
    }
}