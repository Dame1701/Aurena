// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;

namespace Aurena.Extensibility;

/// <summary>
///     One track an ingesting workflow promises to deliver: its position, title, and the file name it will
///     have once the audio has been written. The name is computed by the submitter — it is the same one the
///     encode step writes — so the claimed row already points at where the audio will land.
/// </summary>
public sealed record AlbumIngestionTrack(
    int Number,
    int DiscNumber,
    string Title,
    string FileName,
    TimeSpan Duration);

/// <summary>
///     "I am about to produce this album at this location — give me the nodes that record it." Expressed
///     entirely in shared vocabulary (typed ids and primitives), so the requester never names an album type
///     and the contributor never names a disc.
/// </summary>
/// <param name="DirectoryPath">
///     Pool-relative, and already conflict-resolved by the requester: it is the requester that knows what is
///     on disk, and two ingestions must never aim at one folder (the second would adopt the first's row and
///     silently produce nothing).
/// </param>
public sealed record AlbumIngestionRequest(
    MediaPoolId MediaPoolId,
    string DirectoryPath,
    string Name,
    string Artist,
    uint Year,
    string MusicBrainzReleaseId,
    ImmutableArray<AlbumIngestionTrack> Tracks);

/// <summary>
///     The album half of an ingestion chain, split by <i>when</i> it runs, because the audio-producing nodes
///     the requester owns go between the two halves.
/// </summary>
/// <param name="ClaimNodes">
///     Run before a single byte of audio lands. The placeholder row has to exist first, or a scan starting
///     mid-ingestion finds a stray folder and creates a duplicate album (docs/workflow-engine-plan.md §9.3).
/// </param>
/// <param name="CompletionNodes">
///     Run once the files are on disk: tagging, reconciling the claim against what actually landed, indexing
///     for search, artwork. Without them an ingestion produces a playable album that is invisible to search.
/// </param>
public sealed record AlbumIngestionNodes(
    ImmutableArray<WorkflowNodeDefinition> ClaimNodes,
    ImmutableArray<WorkflowNodeDefinition> CompletionNodes);

/// <summary>
///     How a workflow that produces album audio — a CD rip today, an import later — obtains the nodes that
///     record it, without referencing the plugin that owns albums (docs/workflow-engine-plan.md §17.3).
///     <para>
///         The returned definitions are <b>built by the contributor</b>; their parameter types stay
///         <c>internal</c> to it. That is the whole point: the requester asks for a contribution instead of
///         constructing another plugin's node parameters, which is the drift that put albums inside the
///         engine four times (§17.1).
///     </para>
///     <para>
///         No implementation registered → nowhere to put a ripped album → the rip destination, and so the rip,
///         is unavailable. Absence removes the feature, not correctness.
///     </para>
/// </summary>
public interface IAlbumIngestionContributor
{
    /// <summary>Builds the nodes that claim, and later complete, the album described by the request.</summary>
    AlbumIngestionNodes Prepare(AlbumIngestionRequest request);
}