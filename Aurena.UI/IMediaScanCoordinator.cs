// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.UI;

/// <summary>
///     The library-scan walk, as a seam. The <see cref="ScanPoolNode" /> drives it from inside a workflow
///     (so the scan gains recovery, cancellation and Workflows-tab visibility), and depends on this contract
///     rather than the concrete <see cref="MediaScanCoordinator" /> so a node test can substitute the walk.
/// </summary>
public interface IMediaScanCoordinator
{
    /// <summary>True while a scan walk is in progress.</summary>
    bool IsScanning { get; }

    /// <summary>
    ///     Runs one full scan across the given pools (null = every pool), returning the problems hit (per
    ///     directory / consumer), empty on a clean run. A scan already in progress is a no-op.
    /// </summary>
    Task<IReadOnlyList<string>> ScanAsync(
        IReadOnlyCollection<MediaPoolId>? poolIds = null, CancellationToken externalCt = default);

    /// <summary>Cooperatively stop the in-flight walk (a no-op if none is running).</summary>
    void Cancel();
}