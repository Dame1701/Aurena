// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Workflow.Abstractions;

/// <summary>
///     The shared crash-safety convention for nodes that produce files: write to
///     <c>{destination}{Suffix}</c>, then atomically rename onto the destination once the content is complete.
///     A destination that exists is therefore always whole, which is what lets a resumed node treat
///     "output exists" as "this item is done" (§5.1).
/// </summary>
public static class WorkflowPartFile
{
    /// <summary>Appended to a destination path to name its in-progress temp file.</summary>
    public const string Suffix = ".aurena-part";
}