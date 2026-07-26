// --------------------------------------------------------------
//  Copyright (c) 2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Immutable;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;

namespace Album.Plugin.Albums;

/// <summary>
///     One track a producing workflow promises to deliver: its position, title, and the file name it will have
///     once encoded. The name is computed at submit (the same one the encode node writes), so the claimed row
///     already points at where the audio will land.
/// </summary>
internal sealed record AlbumDbStoreTrack(
    int Number, int DiscNumber, string Title, string FileName, TimeSpan Duration);

/// <summary>
///     Template for the <c>album-db-store</c> node: where a produced album will live, the metadata to claim it
///     with, and the tracks it promises. It lives here, <c>internal</c> and beside its node, because a node's
///     parameter type belongs with its node (§17.2 R1); a producer in another plugin — CD rip today, import
///     later — never constructs it, but asks <c>IAlbumIngestionContributor</c> for the built definition.
///     <para>
///         <paramref name="AlbumId" /> is minted by the <b>contributor</b>, not the node: a later node in the
///         same workflow (<c>write-tags</c>) has to name the same album, and since there is no inter-node
///         blackboard it cannot be handed a value the store node invented at run time.
///     </para>
/// </summary>
internal sealed record AlbumDbStoreNodeParameters(
    AlbumId AlbumId,
    MediaPoolId MediaPoolId,
    string DirectoryPath,
    string Name,
    string Artist,
    uint Year,
    string MusicBrainzReleaseId,
    ImmutableArray<AlbumDbStoreTrack> Tracks) : IWorkflowNodeParameters
{
    /// <summary>The logical name this plugin registers the store node under.</summary>
    public const string NodeName = "album-db-store";
}
