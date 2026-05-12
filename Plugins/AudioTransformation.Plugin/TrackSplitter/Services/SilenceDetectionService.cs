// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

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
public class SilenceDetectionService
{
    // 100 ms window at 44100 Hz, mono F32LE → 4410 samples (silence detection)
    //  10 ms window → 441 samples (waveform display — 10× finer for zoom detail)
    private const int SampleRate = 44100;
    private const int WindowSamples = SampleRate / 10; // 100 ms
    private const int WaveformWindowSamples = SampleRate / 100; // 10 ms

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

            var filteredSplits = ApplyMinTrackDuration(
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
            var silenceRegions = new List<(TimeSpan Start, TimeSpan End)>();
            var peaks = new List<float>();
            TimeSpan? silenceStart = null;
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

            var sampleBuffer = new float[WindowSamples];
            var waveformBuffer = new float[WaveformWindowSamples];
            var accumulated = 0;
            var waveformAccumulated = 0;
            var samplePosition = TimeSpan.Zero;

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
                            if (waveformAccumulated > 0)
                            {
                                peaks.Add(ComputePeak(waveformBuffer, waveformAccumulated));
                            }

                            if (accumulated > 0)
                            {
                                FlushWindow(sampleBuffer, accumulated, thresholdDb, ref silenceStart,
                                    minimumSilenceDuration, samplePosition, silenceRegions);
                            }

                            if (silenceStart.HasValue && totalDuration > TimeSpan.Zero)
                            {
                                silenceRegions.Add((silenceStart.Value, totalDuration));
                            }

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

                            for (var i = 0; i < floatCount && !cancellationToken.IsCancellationRequested; i++)
                            {
                                var pcm = BitConverter.ToSingle(bytes, i * 4);

                                // Waveform peak window (10 ms)
                                waveformBuffer[waveformAccumulated++] = pcm;
                                if (waveformAccumulated >= WaveformWindowSamples)
                                {
                                    peaks.Add(ComputePeak(waveformBuffer, waveformAccumulated));
                                    waveformAccumulated = 0;
                                }

                                // Silence detection window (100 ms)
                                sampleBuffer[accumulated++] = pcm;
                                if (accumulated >= WindowSamples)
                                {
                                    FlushWindow(sampleBuffer, accumulated, thresholdDb, ref silenceStart,
                                        minimumSilenceDuration, samplePosition, silenceRegions);
                                    accumulated = 0;
                                    samplePosition += TimeSpan.FromSeconds(WindowSamples / (double)SampleRate);
                                }
                            }

                            if (totalDuration > TimeSpan.Zero)
                            {
                                progress?.Report(Math.Min(
                                    samplePosition.TotalSeconds / totalDuration.TotalSeconds, 1.0));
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

            var splitPoints = silenceRegions
                .Select(r => r.Start + TimeSpan.FromTicks((r.End - r.Start).Ticks / 2))
                .OrderBy(t => t)
                .ToList();

            return (splitPoints, totalDuration, peaks.ToArray());
        }, cancellationToken);
    }

    // ─── Min-track-duration filter ───────────────────────────────────────────

    /// <summary>
    ///     Removes split points that would produce a track shorter than
    ///     <paramref name="minTrackDuration" />.  Uses a greedy forward pass: walk the
    ///     segments left-to-right, accumulating duration until the threshold is met before
    ///     accepting the next split.  The final segment (trailing the last kept split) is
    ///     also checked; if it is too short the last split point is dropped so the short
    ///     tail is merged into the previous track.
    /// </summary>
    private static List<TimeSpan> ApplyMinTrackDuration(
        List<TimeSpan> splitPoints,
        TimeSpan totalDuration,
        TimeSpan minTrackDuration)
    {
        if (minTrackDuration <= TimeSpan.Zero || splitPoints.Count == 0)
        {
            return splitPoints;
        }

        var result = new List<TimeSpan>(splitPoints.Count);
        var segmentStart = TimeSpan.Zero;

        foreach (var split in splitPoints.OrderBy(t => t))
        {
            if (split - segmentStart >= minTrackDuration)
            {
                result.Add(split);
                segmentStart = split;
            }
            // Otherwise this split would create a segment that's too short — skip it
        }

        // If the tail after the last kept split is shorter than the threshold, drop that
        // split point so the tail merges back into the preceding track
        while (result.Count > 0 && totalDuration - result[^1] < minTrackDuration)
        {
            result.RemoveAt(result.Count - 1);
        }

        return result;
    }

    // ─── RMS helpers ─────────────────────────────────────────────────────────

    private static void FlushWindow(
        float[] samples,
        int count,
        double thresholdDb,
        ref TimeSpan? silenceStart,
        TimeSpan minimumSilenceDuration,
        TimeSpan windowPosition,
        List<(TimeSpan Start, TimeSpan End)> silenceRegions)
    {
        var rms = ComputeRmsDb(samples, count);
        var isSilent = rms <= thresholdDb;

        if (isSilent && silenceStart is null)
        {
            silenceStart = windowPosition;
        }
        else if (!isSilent && silenceStart is not null)
        {
            if (windowPosition - silenceStart.Value >= minimumSilenceDuration)
            {
                silenceRegions.Add((silenceStart.Value, windowPosition));
            }

            silenceStart = null;
        }
    }

    private static float ComputePeak(float[] samples, int count)
    {
        var peak = 0f;
        for (var i = 0; i < count; i++)
        {
            var abs = Math.Abs(samples[i]);
            if (abs > peak)
            {
                peak = abs;
            }
        }

        return peak;
    }

    private static double ComputeRmsDb(float[] samples, int count)
    {
        if (count == 0)
        {
            return double.MinValue;
        }

        var sumSq = 0.0;
        for (var i = 0; i < count; i++)
        {
            sumSq += (double)samples[i] * samples[i];
        }

        var rms = Math.Sqrt(sumSq / count);
        return rms > 0 ? 20.0 * Math.Log10(rms) : double.MinValue;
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