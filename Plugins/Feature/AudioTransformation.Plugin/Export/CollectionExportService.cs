// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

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

        return collection.OrderedTracks
            .Where(track => selected is null || selected.Contains(track.Id))
            .Where(track => !string.IsNullOrWhiteSpace(track.FilePath)
                            && File.Exists(mediaPoolService.ResolvePath(track)))
            .ToList();
    }

    // A contributor claims exactly the collections that must produce their audio (retro), and those are the
    // ones that cannot be copied as-is — so "may we offer keep-original?" is just "is there no contributor?".
    // Only that contributor knows a submit-time blocking reason (an unknown tune length); nobody else has one.
    public ExportPolicy PolicyFor(TrackCollection collection, IReadOnlyList<ITrack> exportableTracks)
    {
        var contributor = _contributors.FirstOrDefault(c => c.CanContribute(collection));
        return contributor is null
            ? new ExportPolicy(AllowsKeepOriginalFormat: true, BlockingReason: null)
            : new ExportPolicy(AllowsKeepOriginalFormat: false, contributor.DescribeExportBlock(exportableTracks));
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
                    ResumableCopyThreshold: 0))
            // One node, not encode-then-copy: the encode node writes straight to the destination, publishes
            // atomically and skips finished outputs, so a failed export resumes by re-running it (§12.6).
            // Sources are reclaimed only when a producer made them — otherwise they ARE the user's library.
            : new WorkflowNodeDefinition(
                EncodeNodeParameters.NodeName,
                new EncodeNodeParameters(
                    files, profile.Id, DeleteSourcesAfterEncode: !contribution.ProducerNodes.IsEmpty));

        return await workflowEngine.SubmitAsync(new WorkflowDefinition(
            $"Export — {collection.Name}",
            [verify, ..contribution.ProducerNodes, node],
            resourceKey));
    }

    /// <summary>
    ///     Asks the contributors whether this collection's audio has to be <i>produced</i> before it can be
    ///     encoded — a retro tune is synthesised in-process, not decoded, so GStreamer cannot read the file at
    ///     all (§12.7).
    ///     <para>
    ///         <b>No contributor is the normal case, not a failure.</b> An album, playlist or podcast already
    ///         has its files on disk, and exporting them needs nothing any plugin knows; the default below is
    ///         exactly that, so those plugins contribute nothing rather than three copies of one answer.
    ///     </para>
    /// </summary>
    private CollectionExportContribution Prepare(TrackCollection collection, IReadOnlyList<ITrack> tracks)
    {
        var contributor = _contributors.FirstOrDefault(c => c.CanContribute(collection));
        if (contributor is null)
        {
            return new CollectionExportContribution([], [..tracks.Select(mediaPoolService.ResolvePath)]);
        }

        // Keyed on the collection so a resumed workflow reuses the scratch it already produced rather than
        // producing it again, exactly as a resumed CD rip reuses its WAVs.
        var scratchDirectory = Path.Combine(
            Path.GetTempPath(), "aurena-export", collection.CollectionId.ToString());

        return contributor.Prepare(tracks, scratchDirectory);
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
