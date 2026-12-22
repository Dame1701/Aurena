// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.Logging;
using RetroFormats.Plugin.Engine;

namespace RetroFormats.Plugin.Workflow;

/// <summary>Identity for the retro-render node — its logical name + Workflows-tab display.</summary>
internal sealed class RetroRenderNodeIdentity() : NodeIdentity(
    "retro-render", new WorkflowNodeDisplay("Render tunes", "Synthesise the tunes to raw audio", "Waveform"));

/// <summary>
///     Renders retro tunes to raw temp WAVs (docs/workflow-engine-plan.md §12.7, R3) — the producer step of
///     <c>verify-sources → retro-render → encode</c>. SID/MOD/AY are synthesised in-process by the vendored
///     NostalgicPlayer, so GStreamer cannot decode them and the shared <c>encode</c> node needs this to go
///     first. Encoding is deliberately not here, exactly as with <c>cd-rip</c>: this stays a pure render.
///     <para>
///         Idempotent: a WAV that already exists is skipped on a re-run, and each is rendered into a
///         <see cref="WorkflowPartFile.Suffix" /> temp then atomically renamed, so a crash never leaves a
///         truncated WAV that a resume would mistake for a finished one.
///     </para>
///     <para>
///         Several tunes are rendered at once (<see cref="MaxConcurrentRenders" />). Synthesis is CPU-bound and
///         barely faster than realtime, so a collection is otherwise as slow as its total playing time; the
///         tunes are independent — separate agent, provider and output file each — which is what makes the
///         concurrency safe. A single tune gains nothing: emulation is a sequential state machine.
///     </para>
/// </summary>
internal sealed class RetroRenderNode(IRetroRenderer renderer, ILogger<RetroRenderNode> logger)
    : WorkflowNode<RetroRenderNodeIdentity, RetroRenderNodeParameters>
{

    /// <summary>How far a tune must advance before its progress is worth reporting again.</summary>
    private const double ProgressStep = 0.01d;

    /// <summary>
    ///     How many tunes are synthesised at once. Emulation is a sequential state machine, so one tune can only
    ///     ever occupy one core — the concurrency is across tunes, and a collection is the only thing that gains
    ///     from it. Half the logical processors: the emulation keeps a core's FP pipelines busy, so on an SMT
    ///     machine the sibling thread measured ~6% for twice the threads, and the headroom is what keeps the app
    ///     usable while an export runs.
    /// </summary>
    internal int MaxConcurrentRenders { get; init; } = Math.Max(1, Environment.ProcessorCount / 2);

    public override async Task<WorkflowOutcome> StartAsync(
        IWorkflowNodeContext context, CancellationToken cancellationToken)
    {
        var items = Parameters.Items;
        var faulted = 0;

        // One slot per tune, each written only by the task rendering it. With several in flight there is no
        // single tune whose fraction the bar could show, so the bar is their sum — and unlike a completed
        // count alone it keeps moving through a long tune, which matters when a SID renders at barely
        // realtime and a small collection can leave the bar otherwise untouched for minutes.
        var fractions = new double[items.Length];

        // A faulting item has to stop its siblings: the node is going to fault whatever they produce, so
        // letting them run on just burns cores rendering WAVs nothing will consume.
        using var faultSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        try
        {
            await Parallel.ForEachAsync(
                Enumerable.Range(0, items.Length),
                new ParallelOptions
                {
                    MaxDegreeOfParallelism = MaxConcurrentRenders,
                    CancellationToken = faultSource.Token
                },
                async (index, itemToken) =>
                {
                    var item = items[index];
                    var progress = new Progress<double>(fraction =>
                    {
                        // The renderer ticks once per synthesised chunk — thousands of times per tune, and
                        // now from every lane at once. No bar can show that, and each report costs the engine
                        // a status snapshot, so only a visible move is worth forwarding.
                        if (fraction - fractions[index] < ProgressStep)
                        {
                            return;
                        }

                        fractions[index] = fraction;
                        ReportProgress(context, fractions);
                    });

                    if (!await RenderOneAsync(item, progress, itemToken))
                    {
                        Interlocked.Exchange(ref faulted, 1);
                        await faultSource.CancelAsync();
                        return;
                    }

                    fractions[index] = 1d;
                    ReportProgress(context, fractions);
                });
        }
        catch (OperationCanceledException) when (
            Volatile.Read(ref faulted) == 1 && !cancellationToken.IsCancellationRequested)
        {
            // Our own fault signal stopped the siblings. That is a fault to report, not a cancellation to
            // propagate — a cancellation the caller actually asked for still throws, as it did before.
        }

        return Volatile.Read(ref faulted) == 1 ? WorkflowOutcome.Faulted : WorkflowOutcome.Succeeded;
    }

    /// <summary>
    ///     Reports the bar as the sum of every tune's fraction. The other renders' slots are read while they
    ///     are being written, which is harmless here: progress is advisory by contract, and the next tick
    ///     corrects any figure a torn read produced.
    /// </summary>
    private static void ReportProgress(IWorkflowNodeContext context, double[] fractions)
    {
        var rendered = 0d;
        var completed = 0;

        foreach (var fraction in fractions)
        {
            rendered += fraction;
            if (fraction >= 1d)
            {
                completed++;
            }
        }

        // Deliberately not the name of a tune: several render at once, so naming whichever one last ticked
        // just makes the line flicker between them.
        context.ReportProgress(new WorkflowNodeProgress(
            Math.Clamp(rendered / fractions.Length, 0d, 1d), completed, fractions.Length,
            "Rendering tracks"));
    }

    /// <summary>
    ///     Renders one tune, or establishes that it cannot be rendered. Returns <c>false</c> when the item is
    ///     unrenderable and the whole node should fault.
    /// </summary>
    private async Task<bool> RenderOneAsync(
        RetroRenderRequest item, IProgress<double> progress, CancellationToken cancellationToken)
    {
        // Produced by a completed atomic publish on an earlier attempt → skip (idempotent re-run).
        if (File.Exists(item.DestinationWavPath))
        {
            return true;
        }

        // The submit gate already refuses a collection holding an unknown length, but a recovered or
        // retried workflow can reach this node after the DB has changed underneath it. Nothing should ever
        // render an arbitrary length: the file would be silently truncated or loop-padded.
        if (item.Duration <= TimeSpan.Zero)
        {
            logger.LogError(
                "Retro render: '{Path}' subsong {Subsong} has no known length; faulting",
                item.SourcePath, item.SubsongIndex);
            return false;
        }

        if (!File.Exists(item.SourcePath))
        {
            // verify-sources checked this at submit; the file has been moved or deleted since.
            logger.LogError("Retro render: source '{Path}' no longer exists; faulting", item.SourcePath);
            return false;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(item.DestinationWavPath)!);
        var partPath = item.DestinationWavPath + WorkflowPartFile.Suffix;

        await renderer.RenderAsync(
            item.SourcePath, item.SubsongIndex, item.Duration, partPath, progress, cancellationToken);
        File.Move(partPath, item.DestinationWavPath, true);

        return true;
    }

    /// <summary>
    ///     Deletes the temp WAVs this render produced. As with the rip, the output here is pure scratch —
    ///     uncompressed audio on a temp directory that is often a tmpfs — and a faulted workflow will never
    ///     consume it, so leaving it behind would silently cost the user the space.
    /// </summary>
    public override ValueTask RollbackAsync(IWorkflowNodeContext context, CancellationToken cancellationToken)
    {
        foreach (var item in Parameters.Items)
        {
            TryDelete(item.DestinationWavPath);
            TryDelete(item.DestinationWavPath + WorkflowPartFile.Suffix);
        }

        return default;
    }

    private void TryDelete(string path)
    {
        try
        {
            File.Delete(path); // no-op when absent
        }
        catch (Exception ex)
        {
            // Rollback is best-effort cleanup: a scratch file we cannot remove must not mask the real fault.
            logger.LogWarning(ex, "Retro render rollback: could not delete temp WAV '{Path}'", path);
        }
    }
}