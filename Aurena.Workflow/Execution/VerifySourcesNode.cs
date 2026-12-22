// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.Logging;

namespace Aurena.Workflow.Execution;

/// <summary>
///     Checks that every file a later node is going to read is still where the submitter found it. Shown as the
///     chain's <b>Source</b> step, and it names no domain type — "do these paths exist" is as domain-agnostic as
///     copying, so it lives in the engine beside <see cref="FileCopyNode" /> rather than in a plugin.
///     <para>
///         It exists because a workflow's inputs are resolved at <i>submit</i> and read at <i>run</i>, and the
///         library can move underneath in between — a rename relocates a folder, a save rewrites paths, a file
///         is deleted. Without this the drift surfaces halfway through the expensive step, as a failure on file
///         7 of 11 with 6 files already written.
///     </para>
///     <para>
///         A missing file is <see cref="WorkflowOutcome.Faulted" />, not <c>Failed</c>: retrying immediately
///         cannot help, because nothing about re-running puts the file back. It needs a person — and once they
///         have restored it, Retry on the row resumes at this node and re-checks.
///     </para>
/// </summary>
/// <summary>Identity for the engine's source-verification node — its name (from the public params) + display.</summary>
internal sealed class VerifySourcesNodeIdentity() : NodeIdentity(
    VerifySourcesNodeParameters.NodeName,
    new WorkflowNodeDisplay("Source", "The files being drawn from, checked to be still in place", "MusicNotes"));

internal sealed class VerifySourcesNode(ILogger<VerifySourcesNode> logger)
    : WorkflowNode<VerifySourcesNodeIdentity, VerifySourcesNodeParameters>
{
    public override Task<WorkflowOutcome> StartAsync(
        IWorkflowNodeContext context, CancellationToken cancellationToken)
    {
        var paths = Parameters.Paths;
        var missing = new List<string>();

        for (var i = 0; i < paths.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!File.Exists(paths[i]))
            {
                missing.Add(paths[i]);
            }

            context.ReportProgress(WorkflowNodeProgress.ForItems(i + 1, paths.Length));
        }

        if (missing.Count > 0)
        {
            // Logged in full because the status line has room for a count, not a list, and the whole point of
            // failing here is that someone can go and find what moved.
            logger.LogError(
                "Verify sources: {MissingCount} of {TotalCount} file(s) are no longer present: {Missing}",
                missing.Count, paths.Length, string.Join(", ", missing));

            context.ReportProgress(WorkflowNodeProgress.ForItems(
                paths.Length, paths.Length, MissingSummary(missing, paths.Length)));

            return Task.FromResult(WorkflowOutcome.Faulted);
        }

        return Task.FromResult(WorkflowOutcome.Succeeded);
    }

    /// <summary>
    ///     Names the file when a single one is missing — that is the common case and the name is what the user
    ///     needs — and falls back to a count when several are, where a list would not fit.
    /// </summary>
    private static string MissingSummary(IReadOnlyList<string> missing, int total) =>
        missing.Count == 1
            ? $"Missing: {Path.GetFileName(missing[0])}"
            : $"{missing.Count} of {total} files are missing";
}