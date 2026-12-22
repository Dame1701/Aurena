// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Gst;
using Microsoft.Extensions.Logging;
using Constants = Gst.Constants;

namespace AudioTransformation.Plugin.Encoding;

/// <summary>
///     The one loop that drives a running GStreamer pipeline to its end: pull whatever it has produced, then
///     ask the bus whether it has finished or failed, and give up on it if it does neither for too long.
/// </summary>
/// <remarks>
///     Every export, rip and split used to hand-write this loop, and only the encoder's copy knew that a
///     pipeline can post <i>neither</i> end-of-stream nor an error (see <see cref="PipelineStallGuard" />). The
///     others waited for ever. Sharing it makes the guard the default rather than something each caller must
///     remember. The Track Splitter's segment previews are deliberately not driven from here: they end on
///     the user's say-so, wait on <c>AsyncDone</c> rather than end-of-stream, and tolerate an error as an
///     ordinary way to stop.
/// </remarks>
internal static class PipelinePump
{
    // How long to wait on the bus when there is no sink to pull from, so the loop notices cancellation and
    // gets a regular chance to report progress without spinning.
    private static readonly ulong QuietWait = Constants.SECOND / 2;

    /// <summary>
    ///     Pumps <paramref name="bus" /> until the pipeline ends. Returns <c>true</c> when it reached
    ///     end-of-stream, or <c>false</c> when <paramref name="cancellationToken" /> stopped the wait first —
    ///     the caller decides what cancellation means for it.
    /// </summary>
    /// <param name="bus">The pipeline's bus.</param>
    /// <param name="stall">Restarted by every sign of life; once it expires the pump throws.</param>
    /// <param name="logger">Where an error or a stall is recorded before it is thrown.</param>
    /// <param name="description">What is being pumped, in the words of the log and the exception ("encode").</param>
    /// <param name="cancellationToken">Stops the wait. Does not itself throw.</param>
    /// <param name="drain">
    ///     For a pipeline ending in an <c>appsink</c>: consumes what the sink has ready and says whether it
    ///     consumed anything. Tried before the bus each round, so every buffer is drained before the
    ///     end-of-stream posted behind it is acted on — a buffer is pullable before EOS is posted, and
    ///     reading the bus first would truncate the tail.
    /// </param>
    /// <param name="onQuiet">
    ///     Called when the bus had nothing to say; the place to report progress. Returns whether the pipeline
    ///     visibly moved on (see <see cref="WatchPosition" />), which is what restarts the stall clock for a
    ///     pipeline with no sink to drain.
    /// </param>
    /// <exception cref="InvalidOperationException">The pipeline posted an error.</exception>
    /// <exception cref="TimeoutException">The pipeline made no progress for the guard's patience.</exception>
    public static async Task<bool> RunAsync(
        Bus bus,
        PipelineStallGuard stall,
        ILogger logger,
        string description,
        CancellationToken cancellationToken,
        Func<ValueTask<bool>>? drain = null,
        Func<bool>? onQuiet = null)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            if (drain is not null && await drain())
            {
                // Marked after the consumer has finished with it, not before: a client slow to accept the
                // bytes is the pipeline's problem to throttle, not evidence that it has stopped producing.
                stall.Progressed();
                continue;
            }

            using var msg = bus.TimedPopFiltered(
                drain is null ? QuietWait : 0, MessageType.Eos | MessageType.Error);
            if (msg is null)
            {
                if (onQuiet?.Invoke() == true)
                {
                    stall.Progressed();
                }

                if (stall.HasStalled)
                {
                    logger.LogError(
                        "GStreamer {Description} made no progress for {Patience} and posted neither "
                        + "end-of-stream nor an error — giving up on it", description, stall.Patience);
                    throw new TimeoutException(
                        $"The {description} pipeline made no progress for {stall.Patience}.");
                }

                continue;
            }

            if (msg.Type == MessageType.Eos)
            {
                return true;
            }

            msg.ParseError(out var err, out var debug);
            logger.LogError("GStreamer {Description} error: {Error} [{Debug}]", description, err.Message, debug);
            throw new InvalidOperationException($"GStreamer {description} error: {err.Message}");
        }

        return false;
    }

    /// <summary>
    ///     Builds an <c>onQuiet</c> hook that reads the pipeline's position, hands it to
    ///     <paramref name="report" /> (for progress), and says whether it has moved since the last look — the
    ///     evidence that a pipeline with no sink to drain is still working.
    /// </summary>
    public static Func<bool> WatchPosition(Pipeline pipeline, Action<long>? report = null)
    {
        var last = -1L;
        return () =>
        {
            if (!pipeline.QueryPosition(Format.Time, out var position))
            {
                return false;
            }

            report?.Invoke(position);
            if (position <= last)
            {
                return false;
            }

            last = position;
            return true;
        };
    }
}
