// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Workflow;

/// <summary>
///     The engine's tuning knobs (§8, §15). Registered as a singleton; tests override it to run fast.
/// </summary>
public sealed class WorkflowEngineOptions
{
    /// <summary>How many workflows run at once — the throughput limit and, later, the transcode throttle (§8).</summary>
    public int SlotCount { get; init; } = 3;

    /// <summary>Attempts before a repeatedly-failing node is Faulted, so a poisoned job stops re-running (§2).</summary>
    public int RetryCeiling { get; init; } = 5;

    /// <summary>Delay before retrying a failed node, by (1-based) attempt number. Default: capped exponential.</summary>
    public Func<int, TimeSpan> RetryBackoff { get; init; } =
        attempt => TimeSpan.FromSeconds(Math.Min(30, Math.Pow(2, attempt - 1)));

    /// <summary>
    ///     Minimum spacing between advisory progress ticks published for a single workflow, so a tight per-item
    ///     loop cannot flood the bus / Workflows tab (§12.5, §15). State transitions are never throttled.
    /// </summary>
    public TimeSpan ProgressThrottle { get; init; } = TimeSpan.FromMilliseconds(150);

    /// <summary>
    ///     The file-copy node uses a fast whole-file copy below this size and a
    ///     <b>
    ///         resumable, verify-on-resume
    ///         streamed
    ///     </b>
    ///     copy at or above it — the streamed path can be interrupted (crash/cancel/network drop)
    ///     and continues from where it left off on retry. Set to 0 to always stream (e.g. for slow or unreliable
    ///     network targets); raise it to keep local copies on the OS fast path. Default 64 MiB.
    /// </summary>
    public long ResumableCopyThreshold { get; init; } = 64L * 1024 * 1024;
}