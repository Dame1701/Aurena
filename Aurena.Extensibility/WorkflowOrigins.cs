// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Extensibility;

/// <summary>
///     Well-known workflow <c>Origin</c> values shared across assemblies. A workflow's origin says which surface
///     observes it (a tab recognises its own work by matching origin); sharing the constant lets a job submitted
///     from one place be observed as another's — e.g. the Album tab's manual artwork sweep is submitted under the
///     scan origin so the Scan tab tracks it (status message, per-pool breathing, completion) exactly as it does
///     its own scans, while the Album tab still shows it via its origin-independent (shape-based) projection.
/// </summary>
public static class WorkflowOrigins
{
    /// <summary>
    ///     The media-library scan lane — the Scan tab's origin (matches <c>ScanHubViewModel.PluginName</c>), used
    ///     both by the library scan it submits and by the standalone artwork sweep, so the Scan tab observes both.
    /// </summary>
    public const string MediaLibraryScan = "Scan";
}