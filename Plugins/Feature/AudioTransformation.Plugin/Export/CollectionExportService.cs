// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using System.Text.Json;
using AudioTransformation.Plugin.Encoding;
using AudioTransformation.Plugin.Workflow;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Extensibility;
using Aurena.Workflow.Abstractions;

namespace AudioTransformation.Plugin.Export;

/// <summary>
///     Turns a collection plus the export dialog's choice into a submitted workflow
///     (docs/workflow-engine-plan.md §12.6). One implementation serves every kind of collection, because they
///     all derive from <see cref="TrackCollection" /> — so there is no per-plugin export logic to keep in step.
///     <para>
///         Internal: export belongs to this plugin wholesale (§17.4). Other plugins reach it by rendering the
///         contributed <c>ICollectionContextAction</c>, never by calling this.
///     </para>
/// </summary>
internal interface ICollectionExportService
{
    /// <summary>
    ///     The collection's tracks that actually have a file on disk, in export order. Podcast episodes that
    ///     have not been downloaded have nothing to export, so a caller shows this count against the total
    ///     rather than quietly exporting a subset.
    ///     <para>
    ///         <paramref name="selectedTrackIds" /> narrows the result to the rows the user picked; empty or
    ///         null means the whole collection, so a list with no selection behaves exactly as before. The
    ///         order is always the collection's, never the order the user clicked in.
    ///     </para>
    /// </summary>
    IReadOnlyList<ITrack> ExportableTracks(
        TrackCollection collection, IReadOnlyCollection<TrackId>? selectedTrackIds = null);

    /// <summary>Builds and submits the export workflow, returning the id so a caller can report on it.</summary>
    Task<WorkflowId> ExportAsync(
        TrackCollection collection, ExportCollectionOptions options,
        IReadOnlyCollection<TrackId>? selectedTrackIds = null);

    /// <summary>
    ///     The constraints the dialog must honour for this collection, gathered from whichever contributor owns
    ///     it (or the permissive defaults when none does). Passed the tracks that would be exported so a
    ///     blocking reason can be counted against them.
    /// </summary>
    ExportPolicy PolicyFor(TrackCollection collection, IReadOnlyList<ITrack> exportableTracks);
}

/// <summary>
///     What a collection's owner permits the export dialog to offer, and any reason it must refuse.
/// </summary>
/// <param name="AllowsKeepOriginalFormat">
///     Whether "keep original format" (a plain copy) makes sense. False for a <i>produced</i> collection — a
///     retro tune is synthesised, and a copy cannot express a subsong (§12.7) — which is exactly the collections
///     a contributor claims, so this is derived from that rather than being a second thing to declare.
/// </param>
/// <param name="BlockingReason">
///     A user-facing reason the export cannot proceed at all, shown before submit, or <c>null</c>. Comes
///     straight from the owning contributor (e.g. a retro tune of unknown length).
/// </param>
internal sealed record ExportPolicy(bool AllowsKeepOriginalFormat, string? BlockingReason);

internal sealed class CollectionExportService(
    IWorkflowEngine workflowEngine,
    IEncodingProfileService encodingProfileService,
    IMediaPoolService mediaPoolService,
    IEnumerable<ICollectionExportContributor> contributors) : ICollectionExportService
{
    private readonly IReadOnlyList<ICollectionExportContributor> _contributors = contributors.ToList();

    // Resolved before testing for existence: an album's FilePath is relative to its media pool's root, so a
    // raw File.Exists finds nothing and the whole collection reads as unexportable. ResolvePath is the
    // canonical resolver — it maps a pooled track through its pool and passes anything else straight through,
    // which is what lets one implementation serve albums, playlists and podcasts alike.
    public IReadOnlyList<ITrack> ExportableTracks(
        TrackCollection collection, IReadOnlyCollection<TrackId>? selectedTrackIds = null)
    {
        // Filtering the collection's own order by the selection, rather than iterating the selection, is what
        // keeps the result in collection order — a ctrl-click selection arrives in the order it was clicked,
        // and a contributor names its scratch files by position (retro's "000.wav").
        var selected = selectedTrackIds is { Count: > 0 } ? selectedTrackIds.ToHashSet() : null;

        // A produced track (a retro tune) is exportable wherever it lives — whether the collection is wholly
        // retro or a playlist that merely contains one — because its owner produces it before the encode. The
        // "has a file" gate still applies: it checks the tune's ORIGINAL file (the .sid the producer reads),
        // which does exist at submit; the scratch it will render does not exist yet and is not checked here.
        return collection.OrderedTracks
            .Where(track => selected is null || selected.Contains(track.Id))
            .Where(track => !string.IsNullOrWhiteSpace(track.FilePath)
                            && File.Exists(mediaPoolService.ResolvePath(track)))
            .ToList();
    }

    // Keep-original is offered only when nothing among the exportable tracks needs producing: a synthesised
    // tune cannot be copied as-is (a copy cannot express a subsong), so a collection with any produced track
    // is encode-only — whether it is wholly retro or a playlist that merely contains a retro tune. Each
    // producing contributor is asked for a blocking reason (an unknown tune length) over only its own subset,
    // so the count it names matches what it would produce; the reasons are joined for the dialog.
    public ExportPolicy PolicyFor(TrackCollection collection, IReadOnlyList<ITrack> exportableTracks)
    {
        var producedByContributor = exportableTracks
            .GroupBy(track => _contributors.FirstOrDefault(c => c.Produces(track)))
            .Where(group => group.Key is not null)
            .ToList();

        var blocks = producedByContributor
            .Select(group => group.Key!.DescribeExportBlock(group.ToList()))
            .Where(block => block is not null)
            .ToList();

        return new ExportPolicy(
            producedByContributor.Count == 0,
            blocks.Count == 0 ? null : string.Join(" ", blocks));
    }

    public async Task<WorkflowId> ExportAsync(
        TrackCollection collection, ExportCollectionOptions options,
        IReadOnlyCollection<TrackId>? selectedTrackIds = null)
    {
        var tracks = ExportableTracks(collection, selectedTrackIds);
        if (tracks.Count == 0)
        {
            throw new InvalidOperationException(
                $"'{collection.Name}' has no files to export. Callers gate on ExportableTracks first.");
        }

        var destination = options.CreateCollectionSubfolder
            ? Path.Combine(options.DestinationRoot, FileUtilities.SanitizeFileName(collection.Name))
            : options.DestinationRoot;

        // Null profile is the "keep original format" choice, and it is what selects the copy path below.
        var profile = options.ProfileId is { } profileId
            ? (await encodingProfileService.GetAllAsync()).FirstOrDefault(p => p.Id == profileId)
            : null;

        if (options.ProfileId is not null && profile is null)
        {
            throw new InvalidOperationException($"Encoding profile {options.ProfileId} no longer exists.");
        }

        // Source runs first, and always against the tracks' own files rather than whatever the encode step
        // ends up reading: for a producing collection the encode reads scratch that does not exist yet, and
        // what is worth checking is that the originals are still where the library says they are. The list is
        // resolved at submit and read at run, and the library can move underneath in between — checking up
        // front turns "failed on file 7 of 11, six already written" into a clean stop before any work.
        var verify = new WorkflowNodeDefinition(
            VerifySourcesNodeParameters.NodeName,
            new VerifySourcesNodeParameters([..tracks.Select(mediaPoolService.ResolvePath)]));

        var contribution = Prepare(collection, tracks);
        var files = BuildFileMappings(tracks, contribution.SourcePaths, destination, profile);

        // Exclusive on collection + destination so the same export cannot run twice at once; a different
        // collection or destination is a different key and overlaps freely.
        var resourceKey = new WorkflowResourceKey(
            $"collection-export:{collection.CollectionId}:{options.DestinationRoot}");

        var node = profile is null
            ? new WorkflowNodeDefinition(
                FileCopyNodeParameters.NodeName,
                new FileCopyNodeParameters(
                    ExplicitFileMappingPayload.DescriptorKey,
                    JsonSerializer.Serialize(new ExplicitFileMappingPayload(files)),
                    // Always stream resumably: an export destination is commonly a USB disk or a network
                    // share, where the fast whole-file path has nothing to resume from.
                    0))
            // One node, not encode-then-copy: the encode node writes straight to the destination, publishes
            // atomically and skips finished outputs, so a failed export resumes by re-running it (§12.6).
            // Sources are reclaimed only when a producer made them — otherwise they ARE the user's library.
            : new WorkflowNodeDefinition(
                EncodeNode.LogicalName,
                new EncodeNodeParameters(
                    files, profile.Id, !contribution.ProducerNodes.IsEmpty));

        // Verify → [produce] → copy/encode, then optionally the playlist manifest, then optionally a zip that
        // bundles the lot — each added only once the files it depends on are on disk. A produced collection's
        // playlist still lists the encoded outputs, because BuildFileMappings named the destinations up front
        // regardless of how each source is obtained.
        var nodes = new List<WorkflowNodeDefinition>
        {
            verify
        };
        nodes.AddRange(contribution.ProducerNodes);
        nodes.Add(node);

        // Settled once: the playlist path both names the file to write and is an entry in the zip below.
        var playlistPath = options.WritePlaylistFile ? PlaylistPathFor(collection, destination) : null;
        if (playlistPath is not null)
        {
            nodes.Add(BuildPlaylistNode(tracks, files, playlistPath));
        }

        if (options.BundleAsZip)
        {
            nodes.Add(BuildZipNode(collection, files, playlistPath, options.DestinationRoot));
        }

        return await workflowEngine.SubmitAsync(new WorkflowDefinition(
            $"Export — {collection.Name}",
            [..nodes],
            resourceKey));
    }

    // Beside the media, named after the collection: the playlist shares the destination folder so its relative
    // paths resolve. One place, because the zip below has to name the same file.
    private static string PlaylistPathFor(TrackCollection collection, string destination) =>
        Path.Combine(destination, FileUtilities.SanitizeFileName(collection.Name) + ".m3u8");

    /// <summary>
    ///     Builds the write-playlist node from the same destinations the copy/encode node writes, so the manifest
    ///     lists exactly the files that land. Paths are relative — just the file name, since the playlist shares
    ///     the destination folder — which is what makes the exported folder portable to another player.
    /// </summary>
    private static WorkflowNodeDefinition BuildPlaylistNode(
        IReadOnlyList<ITrack> tracks,
        ImmutableArray<WorkflowFileMapping> files,
        string playlistPath)
    {
        var entries = ImmutableArray.CreateBuilder<PlaylistFileEntry>(tracks.Count);
        for (var i = 0; i < tracks.Count; i++)
        {
            entries.Add(new PlaylistFileEntry(
                Path.GetFileName(files[i].DestinationPath),
                (int)Math.Round(tracks[i].Duration.TotalSeconds),
                PlaylistTitle(tracks[i])));
        }

        return new WorkflowNodeDefinition(
            WritePlaylistFileNode.LogicalName,
            new WritePlaylistFileNodeParameters(playlistPath, entries.ToImmutable()));
    }

    /// <summary>
    ///     Builds the zip-bundle node from exactly the files this export produced — each media output, plus the
    ///     playlist when one was written. Entries are rooted at a folder named after the collection so the archive
    ///     extracts to a tidy self-contained folder in which the playlist's relative paths still resolve. The zip
    ///     lands in the destination root beside the loose output (never inside the collection's own subfolder),
    ///     and is produced <i>alongside</i> the files, not instead of them.
    /// </summary>
    private static WorkflowNodeDefinition BuildZipNode(
        TrackCollection collection,
        ImmutableArray<WorkflowFileMapping> files,
        string? playlistPath,
        string destinationRoot)
    {
        var folderName = FileUtilities.SanitizeFileName(collection.Name);

        var artefacts = files.Select(f => f.DestinationPath);
        if (playlistPath is not null)
        {
            artefacts = artefacts.Append(playlistPath);
        }

        var entries = artefacts
            // Forward-slashed, folder-rooted archive paths — the zip convention, and what extracts tidily on any OS.
            .Select(source => new ZipBundleEntry(source, $"{folderName}/{Path.GetFileName(source)}"))
            .ToImmutableArray();

        return new WorkflowNodeDefinition(
            ZipBundleNode.LogicalName,
            new ZipBundleNodeParameters(Path.Combine(destinationRoot, folderName + ".zip"), entries));
    }

    // "Artist - Title" when the source hydrated an artist (a playlist row carries one; an album track does too),
    // else just the title — #EXTINF has room for both and other players show whatever is here.
    private static string PlaylistTitle(ITrack track) =>
        track is IDescribedTrack { ArtistName.Length: > 0 } described
            ? $"{described.ArtistName} - {track.Name}"
            : track.Name;

    /// <summary>
    ///     Routes each track to the contributor that must <i>produce</i> it — a retro tune is synthesised
    ///     in-process, not decoded, so GStreamer cannot read the file at all (§12.7) — and passes the rest
    ///     through as their own files. One routing serves every case: a wholly retro collection (every track
    ///     produced by one contributor), an ordinary album/playlist/podcast (nothing produced, all passed
    ///     through), and a <b>mixed</b> playlist (some tracks produced, the rest passed through). No track has
    ///     more than one producer, because contributors own disjoint track kinds.
    ///     <para>
    ///         <b>No producer is the normal case, not a failure.</b> A track already on disk needs nothing any
    ///         plugin knows, so it resolves to its own path — three plugins do not each restate that answer.
    ///     </para>
    /// </summary>
    private CollectionExportContribution Prepare(TrackCollection collection, IReadOnlyList<ITrack> tracks)
    {
        var producerNodes = new List<WorkflowNodeDefinition>();
        var sourcePaths = new string[tracks.Count];

        // Group the produced tracks by their owning contributor, keeping each group in collection order so a
        // contributor's positional scratch names line up with the tracks it is handed.
        var producedIndicesByContributor = new Dictionary<ICollectionExportContributor, List<int>>();
        for (var i = 0; i < tracks.Count; i++)
        {
            var producer = _contributors.FirstOrDefault(c => c.Produces(tracks[i]));
            if (producer is null)
            {
                sourcePaths[i] = mediaPoolService.ResolvePath(tracks[i]);
                continue;
            }

            if (!producedIndicesByContributor.TryGetValue(producer, out var indices))
            {
                producedIndicesByContributor[producer] = indices = [];
            }

            indices.Add(i);
        }

        foreach (var (producer, indices) in producedIndicesByContributor)
        {
            // Scratch keyed on the collection so a resumed workflow reuses what it already produced (as a
            // resumed CD rip reuses its WAVs), and sub-keyed by contributor so two producers' positional file
            // names cannot collide when a playlist draws produced tracks from more than one plugin.
            var scratchDirectory = Path.Combine(
                Path.GetTempPath(), "aurena-export", collection.CollectionId.ToString(), producer.GetType().Name);

            var contribution = producer.Prepare(indices.Select(i => tracks[i]).ToList(), scratchDirectory);
            producerNodes.AddRange(contribution.ProducerNodes);

            // Slot each produced source back into the whole-collection positions it came from.
            for (var j = 0; j < indices.Count; j++)
            {
                sourcePaths[indices[j]] = contribution.SourcePaths[j];
            }
        }

        return new CollectionExportContribution([..producerNodes], [..sourcePaths]);
    }

    /// <summary>
    ///     Names each output from the database entry rather than the source file, because the DB holds the
    ///     authoritative metadata — a library still full of <c>track01.mp3</c> should not export that way.
    ///     <para>
    ///         The number is the track's <b>position in this collection</b>, not its own track number: a
    ///         playlist draws from many albums, so track numbers collide there while positions cannot. That
    ///         also makes the names unique by construction, so no conflict resolution is needed.
    ///     </para>
    /// </summary>
    private ImmutableArray<WorkflowFileMapping> BuildFileMappings(
        IReadOnlyList<ITrack> tracks,
        ImmutableArray<string> sourcePaths,
        string destination,
        EncodingProfileItem? profile)
    {
        var extension = profile is null ? null : encodingProfileService.FileExtensionFor(profile);
        var files = ImmutableArray.CreateBuilder<WorkflowFileMapping>(tracks.Count);

        for (var i = 0; i < tracks.Count; i++)
        {
            // Positional, as the contract states: a producing collection can back several tracks with one
            // file, so the source cannot be looked up by track or by path.
            var source = sourcePaths[i];

            // Keeping the original format means keeping the source's own extension.
            var fileExtension = extension ?? Path.GetExtension(source).TrimStart('.');
            var fileName = FileUtilities.FormatTrackFileName(i + 1, tracks[i].Name, fileExtension);

            files.Add(new WorkflowFileMapping(source, Path.Combine(destination, fileName)));
        }

        return files.ToImmutable();
    }
}