// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;

namespace Aurena.Workflow.Abstractions;

/// <summary>
///     Template for the <c>verify-sources</c> node: the absolute paths a later node is going to read.
///     <para>
///         Paths rather than a descriptor, because the point is to check the <i>exact</i> set the submitter
///         resolved. A descriptor re-derives at run time, which would quietly paper over the very drift this
///         node exists to catch.
///     </para>
/// </summary>
public sealed record VerifySourcesNodeParameters(ImmutableArray<string> Paths) : IWorkflowNodeParameters
{
    /// <summary>The logical name the engine registers the source-verification node under.</summary>
    public const string NodeName = "verify-sources";
}