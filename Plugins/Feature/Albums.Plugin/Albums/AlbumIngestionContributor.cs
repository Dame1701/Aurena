// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Albums.Plugin.Tracks;
using Aurena.Core.TypedIds;
using Aurena.Extensibility;
using Aurena.Workflow.Abstractions;

namespace Albums.Plugin.Albums;

/// <summary>
///     Album's answer to "record this album a producing workflow is about to lay down" (§17.3). A CD rip — an
///     import later — describes the album it is producing in shared vocabulary and receives the nodes that claim
///     and complete it, built here where the album row is owned. The requester never constructs an album node's
///     parameters, which is the drift §17.1 catalogues.
/// </summary>
internal sealed class AlbumIngestionContributor : IAlbumIngestionContributor
{
    public AlbumIngestionNodes Prepare(AlbumIngestionRequest request)
    {
        // Minted here, not by the requester: db-store creates the row and write-tags names the same album, and
        // with no inter-node blackboard the id has to be fixed at build time so both nodes agree.
        var albumId = AlbumId.Generate();

        var tracks = request.Tracks
            .Select(t => new AlbumDbStoreTrack(t.Number, t.DiscNumber, t.Title, t.FileName, t.Duration))
            .ToImmutableArray();

        // Claim before any byte lands (§9.3): the placeholder row is the anti-duplicate key a mid-ingestion
        // scan resolves against, so it has to exist ahead of the requester's audio-producing nodes.
        var claimNodes = ImmutableArray.Create(
            new WorkflowNodeDefinition(
                AlbumDbStoreNode.LogicalName,
                new AlbumDbStoreNodeParameters(
                    albumId, request.MediaPoolId, request.DirectoryPath, request.Name, request.Artist,
                    request.Year, request.MusicBrainzReleaseId, tracks)));

        // Once the files are on disk: stamp the tags from the sidecars db-store laid down, then reconcile,
        // index and fetch artwork.
        var completionNodes = ImmutableArray.Create(
            new WorkflowNodeDefinition(
                WriteTagsNode.LogicalName, new WriteTagsNodeParameters(albumId)),
            new WorkflowNodeDefinition(
                AlbumFinaliseNode.LogicalName,
                new AlbumFinaliseNodeParameters(request.MediaPoolId, request.DirectoryPath)));

        return new AlbumIngestionNodes(claimNodes, completionNodes);
    }
}