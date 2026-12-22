// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.InteropServices;
using Aurena.Audio.GStreamer;
using Aurena.Audio.GStreamer.Native;
using AudioTransformation.Plugin.Encoding;
using Microsoft.Extensions.Logging;

namespace AudioTransformation.Plugin.TrackSplitter;

/// <summary>
///     Detects silence regions in an audio file by decoding to raw F32LE audio and
///     computing RMS over 100 ms windows via AppSink — avoids the level element's
///     GST_TYPE_ARRAY values.
///     Pass 1 (optional): converts the source to WAV for accurate seeking.
///     Pass 2: computes RMS per window and locates silence regions.
/// </summary>
internal class SilenceDetectionService(GStreamerRuntime runtime, ILogger<SilenceDetectionService> logger)
{
    // Taking the runtime is what guarantees GStreamer is initialised before any pipeline is built here.
    private readonly GStreamerRuntime _runtime = runtime;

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

    private async Task<string> ConvertToWavAsync(
        string filePath,
        CancellationToken cancellationToken)
    {
        var outputPath = Path.Combine(Path.GetTempPath(), $"aurena_presplit_{Guid.NewGuid():N}.wav");

        using var pipeline = GstPipeline.Parse(
            $"filesrc location={QuotePath(filePath)} ! decodebin ! audioconvert ! audioresample ! wavenc ! filesink location={QuotePath(outputPath)}");

        await RunToEosAsync(pipeline, cancellationToken);

        return outputPath;
    }

    // ─── Pass 2 — silence detection via AppSink + managed RMS ────────────────

    private async Task<(List<TimeSpan> SplitPoints, TimeSpan ActualDuration, float[] WaveformPeaks)>
        DetectSilenceAsync(
            string filePath,
            double thresholdDb,
            TimeSpan minimumSilenceDuration,
            IProgress<double>? progress,
            CancellationToken cancellationToken)
    {
        using var pipeline = GstPipeline.Create("silence-detect");
        var src = pipeline.Add("filesrc", "src");
        src.SetText("location", filePath);
        var decodebin = pipeline.Add("decodebin", "decodebin");
        var convert = pipeline.Add("audioconvert", "convert");
        var resample = pipeline.Add("audioresample", "resample");
        var capsFilter = pipeline.Add("capsfilter", "caps");
        capsFilter["caps"] = $"audio/x-raw,format=F32LE,channels=1,rate={SampleRate}";
        var appsinkElement = pipeline.Add("appsink", "sink");
        appsinkElement["max-buffers"] = 4u;
        appsinkElement["drop"] = false;
        appsinkElement["sync"] = false;
        appsinkElement["emit-signals"] = false;
        var appsink = new GstAppSink(appsinkElement);

        src.Link(decodebin);
        // decodebin uses dynamic pads — link to audioconvert when a pad appears
        decodebin.LinkAudioPadsTo(convert);
        convert.Link(resample);
        resample.Link(capsFilter);
        capsFilter.Link(appsinkElement);

        return await Task.Run(async () =>
        {
            var analyzer = new SilenceAnalyzer(SampleRate, thresholdDb, minimumSilenceDuration);
            var totalDuration = TimeSpan.Zero;

            pipeline.SetState(GstState.Playing);

            // Wait briefly for decodebin to pre-roll before querying duration
            for (var attempt = 0; attempt < 20 && totalDuration == TimeSpan.Zero; attempt++)
            {
                Thread.Sleep(50);
                if (pipeline.QueryDuration() is > 0 and var dur)
                {
                    totalDuration = TimeSpan.FromTicks(dur / 100); // ns → ticks (100 ns each)
                }
            }

            var reachedEnd = await PipelinePump.RunAsync(
                pipeline.Bus, PipelineStallGuard.Start(), logger, "silence detection", cancellationToken,
                drain: () => ValueTask.FromResult(AnalyseNextSample(appsink, analyzer, totalDuration, progress)));

            cancellationToken.ThrowIfCancellationRequested();
            if (reachedEnd)
            {
                analyzer.OnEndOfStream(totalDuration);
            }

            return (analyzer.SplitPoints.ToList(), totalDuration, analyzer.WaveformPeaks);
        }, cancellationToken);
    }

    // ─── Shared pipeline helpers ──────────────────────────────────────────────

    private static string QuotePath(string path)
        => $"\"{path.Replace("\\", "\\\\").Replace("\"", "\\\"")}\"";

    // Pulls one decoded block from the sink into the analyser. False means the sink had nothing ready, which is
    // what tells the pump to look at the bus.
    private static bool AnalyseNextSample(
        GstAppSink appsink, SilenceAnalyzer analyzer, TimeSpan totalDuration, IProgress<double>? progress)
    {
        using var sample = appsink.TryPullSample(TimeSpan.FromSeconds(0.1));
        if (sample is null)
        {
            return false;
        }

        var bytes = sample.ToArray();
        var floatCount = bytes.Length / 4;
        analyzer.Process(MemoryMarshal.Cast<byte, float>(bytes.AsSpan(0, floatCount * 4)));

        if (totalDuration > TimeSpan.Zero)
        {
            progress?.Report(Math.Min(analyzer.Position.TotalSeconds / totalDuration.TotalSeconds, 1.0));
        }

        return true;
    }

    private async Task RunToEosAsync(GstPipeline pipeline, CancellationToken cancellationToken)
    {
        await Task.Run(async () =>
        {
            pipeline.SetState(GstState.Playing);

            await PipelinePump.RunAsync(
                pipeline.Bus, PipelineStallGuard.Start(), logger, "wav conversion", cancellationToken,
                onQuiet: PipelinePump.WatchPosition(pipeline));
        }, cancellationToken);
    }
}
