// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Workflow.Abstractions;

namespace RetroFormats.Plugin.Workflow;

/// <summary>
///     One tune to render: which file, which subsong of it, how long to render for, and the temp WAV to
///     produce. Deliberately <i>not</i> a <see cref="WorkflowFileMapping" />: a retro collection keys its tracks
///     on <c>(MediaPoolId, FilePath, SubsongIndex)</c>, so one <c>.sid</c> can back many track rows, and a
///     source→destination pair has nowhere to put the subsong. That is also why retro cannot ship a copy-only
///     export — a copy would duplicate the file under two names and lose the distinction.
///     <para>
///         The duration is carried rather than re-read because it is what tells the render when to stop: a tune
///         has no intrinsic length and a SID loops indefinitely.
///     </para>
/// </summary>
internal sealed record RetroRenderRequest(
    string SourcePath,
    int SubsongIndex,
    TimeSpan Duration,
    string DestinationWavPath);

/// <summary>
///     The render node's template. The WAV destinations are computed once at submit time (there is no
///     inter-node blackboard), so the <c>encode</c> node that follows is handed the same paths as its sources.
/// </summary>
internal sealed record RetroRenderNodeParameters(ImmutableArray<RetroRenderRequest> Items) : IWorkflowNodeParameters;