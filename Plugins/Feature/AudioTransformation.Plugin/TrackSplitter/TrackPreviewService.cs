// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio.GStreamer;
using Aurena.Audio.GStreamer.Native;
using Microsoft.Extensions.Logging;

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
    private GstPipeline? _activePipeline; // set while a segment is playing, null otherwise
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
        // Held across the seek: the playing thread clears _activePipeline under this lock before it releases the
        // pipeline, so a pipeline seen here is never released underneath the call.
        lock (_lock)
        {
            _activePipeline?.SeekSegment(
                (long)(position.TotalSeconds * GstClock.Second),
                (long)(segmentEnd.TotalSeconds * GstClock.Second));
        }
    }

    // ─── GStreamer playback ───────────────────────────────────────────────────

    private void PlayCore(
        string filePath,
        TimeSpan start,
        TimeSpan end,
        Action<TimeSpan> onPosition,
        CancellationToken ct)
    {
        using var pipeline = GstPipeline.Create("preview");
        var src = pipeline.Add("filesrc", "src");
        src.SetText("location", filePath);
        var decode = pipeline.Add("decodebin", "decode");
        var convert = pipeline.Add("audioconvert", "convert");
        var resample = pipeline.Add("audioresample", "resample");
        var sink = pipeline.Add("autoaudiosink", "sink");

        src.Link(decode);
        decode.LinkAudioPadsTo(convert);
        convert.Link(resample);
        resample.Link(sink);

        var bus = pipeline.Bus;

        try
        {
            // Pre-roll to PAUSED so seeking is accurate
            pipeline.SetState(GstState.Paused);

            while (!ct.IsCancellationRequested)
            {
                using var msg = bus.TimedPop(TimeSpan.FromSeconds(0.5),
                    GstMessageType.AsyncDone | GstMessageType.Error);
                if (msg is null)
                {
                    continue;
                }

                if (msg.Type == GstMessageType.Error)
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
            pipeline.SeekSegment(
                (long)(start.TotalSeconds * GstClock.Second),
                (long)(end.TotalSeconds * GstClock.Second));

            pipeline.SetState(GstState.Playing);

            // Expose the live pipeline so SeekTo() can send seek events from the UI thread
            lock (_lock)
            {
                _activePipeline = pipeline;
            }

            while (!ct.IsCancellationRequested)
            {
                using var msg = bus.TimedPop(TimeSpan.FromSeconds(0.1),
                    GstMessageType.Eos | GstMessageType.Error);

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
        }
    }

    private static void ReportPosition(GstPipeline pipeline, Action<TimeSpan> onPosition)
    {
        if (pipeline.QueryPosition() is >= 0 and var pos)
        {
            onPosition(TimeSpan.FromTicks(pos / 100));
        }
    }
}