// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Repository;
using Albums.Plugin.Events;
using Albums.Plugin.Metadata;
using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.Infrastructure.Data;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.Logging;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Albums;

/// <summary>Identity for the album-db-store node — its logical name + Workflows-tab display.</summary>
internal sealed class AlbumDbStoreNodeIdentity() : NodeIdentity(
    "album-db-store", new WorkflowNodeDisplay("Create album", "Create the album row and claim its folder", "FloppyDisk"));

/// <summary>
///     The <b>first</b> node of a producing workflow (§9.3): it creates the album's folder, drops its metadata
///     sidecar, and stakes the placeholder DB entry — before any audio lands in the pool.
///     <para>
///         The ordering is the whole point. A scan resolves an album by
///         <c>(MediaPoolId, pool-relative DirectoryPath)</c>, so the entry <i>is</i> a durable anti-duplicate
///         claim: a scan that runs mid-rip <b>updates</b> this row rather than creating a second album for the
///         same folder. The sidecar goes down at the same moment because the scan reads it as the authoritative
///         source for album-level metadata — so even a mid-rip scan reconciles to the right name and artist
///         instead of guessing from the directory. A transient partial album ("4 of 12 tracks") is accepted and
///         self-heals on the end-of-rip rescan.
///     </para>
///     <para>
///         Idempotent: the find-or-create is keyed on the same pool+directory the scan uses, so a resumed
///         workflow (or a scan that got there first) adopts the existing row instead of duplicating it.
///     </para>
/// </summary>
internal sealed class AlbumDbStoreNode(
    IAlbumReader albumReader,
    IAlbumWriter albumWriter,
    IUnitOfWork<AlbumContext> unitOfWork,
    IMediaPoolService mediaPoolService,
    ISidecarService sidecarService,
    IMemoryMessageBus messageBus,
    ILogger<AlbumDbStoreNode> logger) : WorkflowNode<AlbumDbStoreNodeIdentity, AlbumDbStoreNodeParameters>
{

    public override async Task<WorkflowOutcome> StartAsync(
        IWorkflowNodeContext context, CancellationToken cancellationToken)
    {
        if (mediaPoolService.GetById(Parameters.MediaPoolId) is null)
        {
            // The destination pool was removed between submit and run — there is nowhere to put the album.
            logger.LogError(
                "Album db-store: media pool {MediaPoolId} not found; faulting", Parameters.MediaPoolId);
            return WorkflowOutcome.Faulted;
        }

        var absoluteDirectory = mediaPoolService.Resolve(Parameters.MediaPoolId, Parameters.DirectoryPath);
        Directory.CreateDirectory(absoluteDirectory);

        // Sidecar first: the scan treats it as authoritative for album-level metadata, so it must be on disk
        // before the folder can possibly be walked.
        await sidecarService.WriteAlbumAsync(absoluteDirectory, new AlbumSidecar
        {
            ReleaseName = Parameters.Name,
            ArtistName = Parameters.Artist,
            ReleaseDate = Parameters.Year > 0 ? Parameters.Year.ToString() : string.Empty,
            OriginalReleaseDate = Parameters.Year > 0 ? Parameters.Year.ToString() : string.Empty,
            MbReleaseId = Parameters.MusicBrainzReleaseId,
            TotalTracks = Parameters.Tracks.Length
        });

        // Per-track sidecars too: write-tags reads these back off disk as its tag source, and a mid-rip scan
        // uses them to name tracks correctly instead of guessing from the not-yet-tagged file.
        foreach (var track in Parameters.Tracks)
        {
            await sidecarService.WriteAsync(Path.Combine(absoluteDirectory, track.FileName), new TrackSidecar
            {
                Title = track.Title,
                TrackNumber = (uint)track.Number,
                DiscNumber = (uint)track.DiscNumber
            });
        }

        var existing = await albumReader.FindAlbumByLocationReadOnlyAsync(
            Parameters.MediaPoolId, Parameters.DirectoryPath);
        if (existing is not null)
        {
            // Already claimed — by our own earlier attempt, or by a scan that reached the folder first.
            context.ReportProgress(WorkflowNodeProgress.ForItems(1, 1, Parameters.Name));
            return WorkflowOutcome.Succeeded;
        }

        var album = new Models.Album(Parameters.Name, Parameters.Artist, Parameters.Year)
        {
            // The submitter's id, not a fresh one — write-tags names this same album later.
            Id = Parameters.AlbumId,
            MediaPoolId = Parameters.MediaPoolId,
            DirectoryPath = Parameters.DirectoryPath,
            DateAdded = DateTime.Now
        };

        // Claim the track rows up front as well, pointing at the files encode will produce. The album is
        // therefore complete in the UI from the moment it appears, and write-tags — which iterates
        // album.Tracks — has something to iterate when it runs.
        foreach (var track in Parameters.Tracks)
        {
            album.Tracks.Add(new Models.AlbumTrack($"{Parameters.DirectoryPath}/{track.FileName}")
            {
                AlbumId = album.Id,
                Name = track.Title,
                Index = track.Number,
                DiscNumber = track.DiscNumber,
                Duration = track.Duration,
                MediaPoolId = Parameters.MediaPoolId
            });
        }

        await albumWriter.AddOrUpdateAsync(album);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        albumWriter.Release(album);

        // Announce on the bus so the cache and grid pick the placeholder up on their own lanes — the same
        // notification the scan publishes when it adds an album.
        messageBus.Publish(new AlbumAddedEvent(Models.AlbumSnapshot.From(album)));

        context.ReportProgress(WorkflowNodeProgress.ForItems(1, 1, Parameters.Name));
        return WorkflowOutcome.Succeeded;
    }

    /// <summary>
    ///     Releases the claim when the workflow faults (§11): the placeholder promised an album that will now
    ///     never arrive, so leaving it would show the user a phantom of tracks that do not exist.
    ///     <para>
    ///         The test for "still ours to remove" is <b>on disk, not in the DB</b>: this node creates the track
    ///         rows itself, so a populated <c>album.Tracks</c> proves nothing. A file at the top level of the
    ///         folder means audio really landed — the user has something playable, and a rescan will reconcile
    ///         it — so the album and folder both stay. Only a folder still holding nothing but our own sidecars
    ///         (which live in a metadata sub-folder) is ours to take back.
    ///     </para>
    /// </summary>
    public override async ValueTask RollbackAsync(
        IWorkflowNodeContext context, CancellationToken cancellationToken)
    {
        var absoluteDirectory = mediaPoolService.Resolve(Parameters.MediaPoolId, Parameters.DirectoryPath);
        if (Directory.Exists(absoluteDirectory) && Directory.EnumerateFiles(absoluteDirectory).Any())
        {
            return;
        }

        var album = await albumReader.FindAlbumByLocationReadOnlyAsync(
            Parameters.MediaPoolId, Parameters.DirectoryPath);
        if (album is not null)
        {
            var removedTrackIds = await albumWriter.DeleteAlbumAsync(album.Id);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            messageBus.PublishAlbumsRemoved([album.Id], removedTrackIds);
        }

        TryDeleteDirectory(absoluteDirectory);
    }

    private void TryDeleteDirectory(string absoluteDirectory)
    {
        try
        {
            if (Directory.Exists(absoluteDirectory))
            {
                Directory.Delete(absoluteDirectory, true);
            }
        }
        catch (Exception ex)
        {
            // Best-effort cleanup: a folder we cannot remove must not mask the real fault.
            logger.LogWarning(ex, "Album db-store rollback: could not delete '{Path}'", absoluteDirectory);
        }
    }
}