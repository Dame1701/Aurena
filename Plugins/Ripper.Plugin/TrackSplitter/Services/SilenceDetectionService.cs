// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using GLib;
using Gst;
using Application = Gst.Application;
using Task = System.Threading.Tasks.Task;

namespace Ripper.Plugin.TrackSplitter.Services;

/// <summary>
/// Detects silence regions in an audio file using GStreamer.
/// Pass 1 (optional): converts the source to WAV for accurate seeking.
/// Pass 2: decodes audio through the GStreamer `level` element to find silence.
/// </summary>
public class SilenceDetectionService
{
    /// <summary>
    /// Runs silence detection on <paramref name="filePath"/>.
    /// Returns a list of split-point timestamps (midpoints of silence regions).
    /// </summary>
    public async Task<List<TimeSpan>> DetectSplitPointsAsync(
        string filePath,
        double thresholdDb,
        TimeSpan minimumSilenceDuration,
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
            return await DetectSilenceAsync(
                workingFile, thresholdDb, minimumSilenceDuration, progress, cancellationToken);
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
        Application.Init();

        var outputPath = Path.Combine(Path.GetTempPath(), $"audora_presplit_{Guid.NewGuid():N}.wav");
        var escapedIn = filePath.Replace("\"", "\\\"");
        var escapedOut = outputPath.Replace("\"", "\\\"");

        var pipeline = Parse.Launch(
            $"filesrc location=\"{escapedIn}\" ! decodebin ! audioconvert ! audioresample ! wavenc ! filesink location=\"{escapedOut}\"")
            as Pipeline ?? throw new InvalidOperationException("Failed to build pre-convert pipeline.");

        await RunPipelineToEosAsync(pipeline, cancellationToken);

        return outputPath;
    }

    // ─── Pass 2 — silence detection via `level` element ──────────────────────

    private static async Task<List<TimeSpan>> DetectSilenceAsync(
        string filePath,
        double thresholdDb,
        TimeSpan minimumSilenceDuration,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        Application.Init();

        var pipeline = new Pipeline("silence-detect");
        var src = ElementFactory.Make("filesrc", "src");
        var decode = ElementFactory.Make("decodebin", "decode");
        var convert = ElementFactory.Make("audioconvert", "convert");
        var resample = ElementFactory.Make("audioresample", "resample");
        var level = ElementFactory.Make("level", "level");
        var sink = ElementFactory.Make("fakesink", "sink");

        if (src is null || decode is null || convert is null || resample is null || level is null || sink is null)
        {
            throw new InvalidOperationException("Failed to create GStreamer elements for silence detection.");
        }

        src["location"] = filePath;
        level["interval"] = (ulong)100_000_000; // 100ms in nanoseconds
        level["post-messages"] = true;
        sink["sync"] = false;

        pipeline.Add(src, decode, convert, resample, level, sink);
        src.Link(decode);
        convert.Link(resample);
        resample.Link(level);
        level.Link(sink);

        decode.PadAdded += (_, args) =>
        {
            var sinkPad = convert.GetStaticPad("sink");
            if (sinkPad is { IsLinked: false })
            {
                args.NewPad.Link(sinkPad);
            }
        };

        var silenceRegions = new List<(TimeSpan Start, TimeSpan End)>();
        TimeSpan? silenceStart = null;
        var totalDuration = TimeSpan.Zero;

        var tcs = new TaskCompletionSource<bool>();
        var bus = pipeline.Bus;
        bus.AddSignalWatch();

        bus.Message += (_, args) =>
        {
            var msg = args.Message;

            if (msg.Type == MessageType.Element)
            {
                var structure = msg.Structure;
                if (structure?.Name != "level")
                {
                    return;
                }

                // Lazily query total duration for progress reporting
                if (totalDuration == TimeSpan.Zero && pipeline.QueryDuration(Format.Time, out var dur) && dur > 0)
                {
                    totalDuration = TimeSpan.FromTicks(dur / 100);
                }

                TimeSpan position = TimeSpan.Zero;
                if (pipeline.QueryPosition(Format.Time, out var pos))
                {
                    position = TimeSpan.FromTicks(pos / 100);
                }

                var maxRms = GetMaxRmsFromStructure(structure);
                var isSilent = maxRms <= thresholdDb;

                if (isSilent && silenceStart is null)
                {
                    silenceStart = position;
                }
                else if (!isSilent && silenceStart is not null)
                {
                    var silenceEnd = position;
                    var duration = silenceEnd - silenceStart.Value;
                    if (duration >= minimumSilenceDuration)
                    {
                        silenceRegions.Add((silenceStart.Value, silenceEnd));
                    }

                    silenceStart = null;
                }

                if (totalDuration > TimeSpan.Zero)
                {
                    progress?.Report(position.TotalSeconds / totalDuration.TotalSeconds);
                }
            }
            else if (msg.Type == MessageType.Eos)
            {
                if (silenceStart is not null && totalDuration > TimeSpan.Zero)
                {
                    silenceRegions.Add((silenceStart.Value, totalDuration));
                }

                tcs.TrySetResult(true);
            }
            else if (msg.Type == MessageType.Error)
            {
                msg.ParseError(out var err, out var debug);
                tcs.TrySetException(new InvalidOperationException($"GStreamer error: {err.Message} ({debug})"));
            }
        };

        pipeline.SetState(State.Playing);

        using var reg = cancellationToken.Register(() =>
        {
            pipeline.SetState(State.Null);
            tcs.TrySetCanceled();
        });

        await tcs.Task;
        pipeline.SetState(State.Null);
        pipeline.Dispose();

        return silenceRegions
            .Select(r => r.Start + TimeSpan.FromTicks((r.End - r.Start).Ticks / 2))
            .OrderBy(t => t)
            .ToList();
    }

    private static double GetMaxRmsFromStructure(Gst.Structure structure)
    {
        try
        {
            var rmsVal = structure.GetValue("rms");
            if (rmsVal.Val is double[] arr && arr.Length > 0)
            {
                return arr.Max();
            }

            if (rmsVal.Val is double d)
            {
                return d;
            }
        }
        catch
        {
            // Treat as silence if we can't read the value
        }

        return double.MinValue;
    }

    private static async Task RunPipelineToEosAsync(Pipeline pipeline, CancellationToken cancellationToken)
    {
        var tcs = new TaskCompletionSource<bool>();
        var bus = pipeline.Bus;
        bus.AddSignalWatch();

        bus.Message += (_, args) =>
        {
            var msg = args.Message;
            if (msg.Type == MessageType.Eos)
            {
                tcs.TrySetResult(true);
            }
            else if (msg.Type == MessageType.Error)
            {
                msg.ParseError(out var err, out var debug);
                tcs.TrySetException(new InvalidOperationException($"GStreamer error: {err.Message} ({debug})"));
            }
        };

        pipeline.SetState(State.Playing);

        using var reg = cancellationToken.Register(() =>
        {
            pipeline.SetState(State.Null);
            tcs.TrySetCanceled();
        });

        await tcs.Task;
        pipeline.SetState(State.Null);
        pipeline.Dispose();
    }
}
