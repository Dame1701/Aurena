// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core.Abstractions;
using Aurena.Core.Models;
using Aurena.Workflow.Abstractions;

namespace Aurena.Extensibility;

/// <summary>
///     What a contributor promises to hand the export chain: the nodes that must run before the encode/copy
///     step, and the files that step will then read.
/// </summary>
/// <param name="ProducerNodes">
///     Zero or more nodes that <i>produce</i> <see cref="SourcePaths" /> — empty for a collection whose files
///     already exist on disk (album, playlist, podcast), one <c>retro-render</c> node for a retro collection
///     whose tunes have to be synthesised first. The node's own parameter type stays <c>internal</c> to the
///     contributing plugin: the export submitter receives a built definition and never names it.
/// </param>
/// <param name="SourcePaths">
///     The absolute path the encode/copy step reads for each track, <b>positionally aligned</b> with the track
///     list passed to <see cref="ICollectionExportContributor.Prepare" />. Positional rather than keyed by
///     track because outputs are already named by position (a playlist draws from many albums, so track
///     numbers collide there while positions cannot) — and because a retro collection can back several tracks
///     with one file, so the source path is not unique per collection.
/// </param>
public sealed record CollectionExportContribution(
    ImmutableArray<WorkflowNodeDefinition> ProducerNodes,
    ImmutableArray<string> SourcePaths);

/// <summary>
///     How a collection-owning plugin contributes its half of an export, without the exporter knowing what
///     kind of collection it holds (docs/workflow-engine-plan.md §17.3).
///     <para>
///         Contributions are <b>discovered, and empty is a valid answer</b>: no contributor claims the
///         collection → it cannot be exported → the menu entry is simply not there. That is what lets a
///         plugin's absence remove functionality without ever removing correctness.
///     </para>
/// </summary>
public interface ICollectionExportContributor
{
    /// <summary>Whether this contributor owns <paramref name="collection" />'s kind. Exactly one should.</summary>
    bool CanContribute(TrackCollection collection);

    /// <summary>
    ///     Whether this contributor would have to <i>produce</i> this track's audio before anything can read it
    ///     — a retro tune is synthesised in-process, so its file can be neither decoded nor copied as audio.
    ///     Asked per track and independently of <see cref="CanContribute" />, so a <b>heterogeneous</b>
    ///     collection (a playlist mixing ordinary files with a retro tune) can tell which of its tracks a
    ///     contributor must produce even though the collection itself is not that contributor's kind.
    ///     <para>
    ///         A track this returns true for, in a collection <b>no contributor claims</b>, has no producer to
    ///         run — so it cannot be exported here and is dropped, reported as a shortfall rather than fed
    ///         undecodable to the encode (docs/workflow-engine-plan.md §12.7). In a collection this contributor
    ///         <i>does</i> claim, its tracks are produced by <see cref="Prepare" /> as before and the answer
    ///         here is moot. Default false: a plugin with nothing to produce (all but retro today) says so
    ///         without restating it.
    ///     </para>
    /// </summary>
    bool Produces(ITrack track) => false;

    /// <summary>
    ///     A user-facing reason this collection cannot be exported, shown <i>before</i> submit, or <c>null</c>
    ///     when it may proceed. This is for a fault the user can fix, not a routine absence: a retro tune whose
    ///     length was never established renders silently wrong (truncated or loop-padded), so the export is
    ///     refused and the cause named — distinct from an un-downloaded podcast episode, which is quietly
    ///     excluded. Called against the same exportable <paramref name="tracks" /> that <see cref="Prepare" />
    ///     will receive, so the count it names matches what would be produced.
    /// </summary>
    string? DescribeExportBlock(IReadOnlyList<ITrack> tracks);

    /// <summary>
    ///     Builds the producer half of the export for <paramref name="tracks" /> — the tracks the caller has
    ///     already established are exportable, in export order.
    /// </summary>
    /// <param name="scratchDirectory">
    ///     A directory private to this workflow, for intermediate files a producer node creates. Computed by
    ///     the submitter (as the CD rip does) because there is no inter-node blackboard: the node that
    ///     produces a file and the node that consumes it must both be handed the same path at submit time.
    ///     A contributor with nothing to produce ignores it and creates nothing.
    /// </param>
    CollectionExportContribution Prepare(IReadOnlyList<ITrack> tracks, string scratchDirectory);
}