// --------------------------------------------------------------
//  Copyright (c) 2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Immutable;
using AudioTransformation.Plugin.Data.Models;
using AudioTransformation.Plugin.Workflow;
using Aurena.Core;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Extensibility;
using Aurena.Workflow.Abstractions;
using AudioTransformation.Plugin.Encoding;

namespace AudioTransformation.Plugin.CdRipper;

/// <summary>
///     Turns "rip these tracks" into a submitted, durable, recoverable workflow (§12.3). This is the whole
///     producer pipeline in one place — the ViewModel no longer runs a rip loop, it submits and watches the
///     Workflows tab.
/// </summary>
internal interface ICdRipSubmissionService
{
    Task<WorkflowId> SubmitRipAsync(
        Disc disc, IReadOnlyList<DiscTrack> tracks, MediaPool pool, EncodingProfileItem profile,
        string fileExtension, string device);
}

/// <summary>
///     Assembles a rip workflow: <c>[album claim] → cd-rip → encode → [album completion]</c>. The album halves
///     are contributed by whoever owns albums (<see cref="IAlbumIngestionContributor" />), so this plugin never
///     names an album node's parameters or references <c>Album.Plugin</c> — it describes the album it is about to
///     produce and slots its own audio-producing nodes between the claim and completion the contributor returns
///     (§17.3).
///     <para>
///         <b>Claim first, deliberately.</b> The encode node writes straight into the pool, so if a scan starts
///         mid-rip it would find a stray folder and create a duplicate album. The placeholder entry has to exist
///         before the first byte lands (§9.3) — which is why the contributor's claim nodes run ahead of cd-rip.
///         The rip itself is safe: its WAVs are temp files outside the pool.
///     </para>
///     <para>
///         <b>Everything is computed here, once.</b> There is no inter-node blackboard, so a node cannot hand a
///         value to its successor: the pool-relative directory and every file name are resolved at submit and
///         handed to each node that needs them. That is also what keeps the nodes idempotent — a resumed workflow
///         recomputes nothing and so cannot drift.
///     </para>
/// </summary>
internal sealed class CdRipSubmissionService(
    IWorkflowEngine workflowEngine, IAlbumIngestionContributor albumIngestion) : ICdRipSubmissionService
{
    public Task<WorkflowId> SubmitRipAsync(
        Disc disc, IReadOnlyList<DiscTrack> tracks, MediaPool pool, EncodingProfileItem profile,
        string fileExtension, string device)
    {
        var artist = FileUtilities.SanitizeFileName(disc.Artist.OrFallback(Disc.UnknownArtist));

        // Never aim two rips at one folder. The album claim keys on (pool, directory), so a second rip reusing a
        // claimed directory would adopt the first one's row and encode would skip every destination as "already
        // produced" — the disc would silently not be ripped, and the workflow would still report success. A
        // failed MusicBrainz lookup leaves every disc titled "Unknown Album", which turns that from a same-name
        // coincidence into the normal case.
        //
        // The test is bare existence, not emptiness: a rip that has claimed its folder but not yet encoded
        // into it has no audio there yet, and must still be treated as occupied.
        var title = FileUtilities.ResolveNameConflict(
            FileUtilities.SanitizeFileName(disc.Title.OrFallback(Disc.UnknownTitle)),
            candidate => Directory.Exists(Path.Combine(pool.RootPath, artist, candidate)));

        var directoryPath = $"{artist}/{title}";

        // Temp WAVs live outside the pool so a mid-rip scan can never see them. Keyed on a fresh id — unique per
        // submission and baked into the persisted parameters — so a resumed workflow reuses the same scratch
        // files rather than re-ripping what it already lifted. (This used the album id, which is now the
        // contributor's to mint; the scratch key is this submitter's own concern.)
        var scratchDirectory = Path.Combine(Path.GetTempPath(), "aurena-rip", Guid.NewGuid().ToString());

        var claimedTracks = ImmutableArray.CreateBuilder<AlbumIngestionTrack>(tracks.Count);
        var wavs = ImmutableArray.CreateBuilder<CdRipTrackRequest>(tracks.Count);
        var encodes = ImmutableArray.CreateBuilder<WorkflowFileMapping>(tracks.Count);

        foreach (var track in tracks)
        {
            var fileName = FileUtilities.FormatTrackFileName(track.Number, track.Title, fileExtension);
            var wavPath = Path.Combine(scratchDirectory, $"{track.Number:D2}.wav");

            claimedTracks.Add(new AlbumIngestionTrack(
                track.Number, track.DiscNumber, track.Title, fileName, track.Duration));
            wavs.Add(new CdRipTrackRequest(track.Number, wavPath));
            encodes.Add(new WorkflowFileMapping(wavPath, Path.Combine(pool.RootPath, artist, title, fileName)));
        }

        var ingestion = albumIngestion.Prepare(new AlbumIngestionRequest(
            pool.Id, directoryPath, disc.Title.OrFallback(Disc.UnknownTitle),
            disc.Artist.OrFallback(Disc.UnknownArtist), (uint)disc.Year, disc.MusicBrainzReleaseId,
            claimedTracks.ToImmutable()));

        // This plugin's own audio-producing pair, run between the contributor's claim and completion halves.
        // DeleteSourcesAfterEncode: the WAVs are scratch this workflow created and nothing else will ever want —
        // a whole disc of uncompressed audio, on a temp directory that is often a tmpfs. Encode is the last node
        // that reads them, so it reclaims each one as it goes.
        var producerNodes = ImmutableArray.Create(
            new WorkflowNodeDefinition(
                CdRipNode.LogicalName, new CdRipNodeParameters(device, wavs.ToImmutable())),
            new WorkflowNodeDefinition(
                EncodeNodeParameters.NodeName,
                new EncodeNodeParameters(encodes.ToImmutable(), profile.Id, DeleteSourcesAfterEncode: true)));

        var nodes = ingestion.ClaimNodes.AddRange(producerNodes).AddRange(ingestion.CompletionNodes);

        // Exclusive on the drive: two rips of the same disc cannot interleave, and nor can a rip and a preview
        // fight over the device. A second drive is a different key and overlaps freely.
        return workflowEngine.SubmitAsync(new WorkflowDefinition(
            $"Rip — {disc.Title.OrFallback(Disc.UnknownTitle)}",
            nodes,
            new WorkflowResourceKey($"cd-rip:{device}")));
    }
}
