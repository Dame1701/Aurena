// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio.GStreamer;
using Gst;
using Microsoft.Extensions.Logging;
using Constants = Gst.Constants;
using Task = System.Threading.Tasks.Task;

namespace AudioTransformation.Plugin.TrackSplitter;

/// <summary>
///     Plays a segment of an audio file (from <c>start</c> to <c>end</c>) via GStreamer's
///     autoaudiosink.  Only one segment plays at a time; starting a new one cancels the
///     previous automatically.
/// </summary>
internal class TrackPreviewService(GStreamerRuntime runtime, ILogger<TrackPreviewService> logger)
    : ISegmentPreview, IDisposable
{
    // Taking the runtime is what guarantees GStreamer is initialised before a preview pipeline is built.
    private readonly GStreamerRuntime _runtime = runtime;
    private readonly Lock _lock = new();
    private Element? _activePipeline; // set while a segment is playing, null otherwise
    private CancellationTokenSource? _cts;

    public void Dispose()
    {
        Stop();
    }

    public void PlaySegment(
        string filePath,
        TimeSpan start,
        TimeSpan end,
        Action<TimeSpan> onPosition,
        Action onStopped)
    {
        CancellationTokenSource cts;
        lock (_lock)
        {
            _cts?.Cancel();
            cts = new CancellationTokenSource();
            _cts = cts;
        }

        Task.Run(() =>
        {
            try
            {
                PlayCore(filePath, start, end, onPosition, cts.Token);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                // Best-effort preview — a failure must not crash the app, but log it so it isn't
                // lost: a silently-dead preview is otherwise indistinguishable from a successful
                // one that simply produced no sound.
                logger.LogError(ex, "Track preview playback failed for {File}", filePath);
            }
            finally
            {
                onStopped();
            }
        });
    }

    public void Stop()
    {
        lock (_lock)
        {
            _cts?.Cancel();
        }
    }

    /// <summary>
    ///     Seeks the currently-playing pipeline to <paramref name="position" />, keeping
    ///     <paramref name="segmentEnd" /> as the stop point.  No-op if nothing is playing.
    /// </summary>
    public void SeekTo(TimeSpan position, TimeSpan segmentEnd)
    {
        Element? pipeline;
        lock (_lock)
        {
            pipeline = _activePipeline;
        }

        if (pipeline is null)
        {
            return;
        }

        var posNs = (long)(position.TotalSeconds * Constants.SECOND);
        var endNs = (long)(segmentEnd.TotalSeconds * Constants.SECOND);
        pipeline.Seek(1.0, Format.Time,
            SeekFlags.Flush | SeekFlags.Accurate,
            SeekType.Set, posNs,
            SeekType.Set, endNs);
    }

    // ─── GStreamer playback ───────────────────────────────────────────────────

    private void PlayCore(
        string filePath,
        TimeSpan start,
        TimeSpan end,
        Action<TimeSpan> onPosition,
        CancellationToken ct)
    {
        var src = ElementFactory.Make("filesrc", "src") ?? throw new InvalidOperationException("filesrc not found");
        var decode = ElementFactory.Make("decodebin", "decode") ??
                     throw new InvalidOperationException("decodebin not found");
        var convert = ElementFactory.Make("audioconvert", "convert") ??
                      throw new InvalidOperationException("audioconvert not found");
        var resample = ElementFactory.Make("audioresample", "resample") ??
                       throw new InvalidOperationException("audioresample not found");
        var sink = ElementFactory.Make("autoaudiosink", "sink") ??
                   throw new InvalidOperationException("autoaudiosink not found");

        src["location"] = filePath;

        var pipeline = new Pipeline("preview");
        pipeline.Add(src, decode, convert, resample, sink);
        src.Link(decode);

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

        convert.Link(resample);
        resample.Link(sink);

        var bus = pipeline.Bus;

        try
        {
            // Pre-roll to PAUSED so seeking is accurate
            pipeline.SetState(State.Paused);

            while (!ct.IsCancellationRequested)
            {
                using var msg = bus.TimedPopFiltered(Constants.SECOND / 2,
                    MessageType.AsyncDone | MessageType.Error);
                if (msg is null)
                {
                    continue;
                }

                if (msg.Type == MessageType.Error)
                {
                    return;
                }

                break; // AsyncDone — ready to seek
            }

            if (ct.IsCancellationRequested)
            {
                return;
            }

            // Seek to [start, end]; GStreamer emits EOS when stop position is reached
            var startNs = (long)(start.TotalSeconds * Constants.SECOND);
            var endNs = (long)(end.TotalSeconds * Constants.SECOND);
            pipeline.Seek(1.0, Format.Time,
                SeekFlags.Flush | SeekFlags.Accurate,
                SeekType.Set, startNs,
                SeekType.Set, endNs);

            pipeline.SetState(State.Playing);

            // Expose the live pipeline so SeekTo() can send seek events from the UI thread
            lock (_lock)
            {
                _activePipeline = pipeline;
            }

            while (!ct.IsCancellationRequested)
            {
                using var msg = bus.TimedPopFiltered(Constants.SECOND / 10,
                    MessageType.Eos | MessageType.Error);

                ReportPosition(pipeline, onPosition);

                if (msg is null)
                {
                    continue;
                }

                break; // EOS or error — done
            }
        }
        finally
        {
            lock (_lock)
            {
                _activePipeline = null;
            }

            bus.Release();
            pipeline.Destroy();
        }
    }

    private static void ReportPosition(Pipeline pipeline, Action<TimeSpan> onPosition)
    {
        if (pipeline.QueryPosition(Format.Time, out var pos) && pos >= 0)
        {
            onPosition(TimeSpan.FromTicks(pos / 100));
        }
    }
}