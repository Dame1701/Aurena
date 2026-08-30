// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Audio.GStreamer;
using Gst;
using Gst.App;
using Application = Gst.Application;
using Constants = Gst.Constants;
using Task = System.Threading.Tasks.Task;

namespace AudioTransformation.Plugin.TrackSplitter;

/// <summary>
///     Decodes an audio file and computes peak amplitude over 100 ms windows,
///     producing a compact float[] suitable for waveform display.
///     Uses the same GStreamer AppSink pipeline as SilenceDetectionService.
/// </summary>
internal class WaveformSamplingService
{
    private const int SampleRate = 44100;
    private const int WindowSamples = SampleRate / 10; // 100 ms

    public Task<float[]> SampleAsync(
        string filePath,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        Application.Init();

        var src = ElementFactory.Make("filesrc", "src") ??
                  throw new InvalidOperationException("GStreamer element 'filesrc' not found.");
        var decodebin = ElementFactory.Make("decodebin", "decodebin") ??
                        throw new InvalidOperationException("GStreamer element 'decodebin' not found.");
        var convert = ElementFactory.Make("audioconvert", "convert") ??
                      throw new InvalidOperationException("GStreamer element 'audioconvert' not found.");
        var resample = ElementFactory.Make("audioresample", "resample") ??
                       throw new InvalidOperationException("GStreamer element 'audioresample' not found.");
        var capsFilter = ElementFactory.Make("capsfilter", "caps") ??
                         throw new InvalidOperationException("GStreamer element 'capsfilter' not found.");
        var appsink = new AppSink("sink");

        src["location"] = filePath;
        capsFilter["caps"] = Caps.FromString($"audio/x-raw,format=F32LE,channels=1,rate={SampleRate}");
        appsink.MaxBuffers = 4;
        appsink.Drop = false;
        appsink.Sync = false;
        appsink.EmitSignals = false;

        var pipeline = new Pipeline("waveform-sample");
        pipeline.Add(src, decodebin, convert, resample, capsFilter, appsink);
        src.Link(decodebin);
        decodebin.PadAdded += (_, args) =>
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
        convert.Link(resample);
        resample.Link(capsFilter);
        capsFilter.Link(appsink);

        return Task.Run(() =>
        {
            var peaks = new List<float>();
            var sampleBuffer = new float[WindowSamples];
            var accumulated = 0;
            var samplePos = TimeSpan.Zero;
            var totalDuration = TimeSpan.Zero;

            var bus = pipeline.Bus;
            pipeline.SetState(State.Playing);

            for (var attempt = 0; attempt < 20 && totalDuration == TimeSpan.Zero; attempt++)
            {
                Thread.Sleep(50);
                if (pipeline.QueryDuration(Format.Time, out var dur) && dur > 0)
                {
                    totalDuration = TimeSpan.FromTicks(dur / 100);
                }
            }

            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    using var msg = bus.TimedPopFiltered(0, MessageType.Eos | MessageType.Error);
                    if (msg is not null)
                    {
                        if (msg.Type == MessageType.Eos)
                        {
                            if (accumulated > 0)
                            {
                                peaks.Add(ComputePeak(sampleBuffer, accumulated));
                            }

                            break;
                        }

                        if (msg.Type == MessageType.Error)
                        {
                            msg.ParseError(out var err, out _);
                            throw new InvalidOperationException($"GStreamer error: {err.Message}");
                        }
                    }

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
                                sampleBuffer[accumulated++] = BitConverter.ToSingle(bytes, i * 4);

                                if (accumulated >= WindowSamples)
                                {
                                    peaks.Add(ComputePeak(sampleBuffer, accumulated));
                                    accumulated = 0;
                                    samplePos += TimeSpan.FromSeconds(WindowSamples / (double)SampleRate);

                                    if (totalDuration > TimeSpan.Zero)
                                    {
                                        progress?.Report(Math.Min(
                                            samplePos.TotalSeconds / totalDuration.TotalSeconds, 1.0));
                                    }
                                }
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
                pipeline.SetState(State.Null);
                bus.Release();
                appsink.Dispose();
                pipeline.Destroy();
            }

            return peaks.ToArray();
        }, cancellationToken);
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
}