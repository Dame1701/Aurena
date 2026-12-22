// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Repository;
using Albums.Plugin.MediaScan;
using Aurena.Core;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.Logging;

namespace Albums.Plugin.Albums;

/// <summary>Identity for the album-pointer-flip node — its logical name + Workflows-tab display.</summary>
internal sealed class AlbumPointerFlipNodeIdentity() : NodeIdentity(
    "album-pointer-flip", new WorkflowNodeDisplay("Update location", "Point the album's tracks at their new folder", "MapPin"));

/// <summary>
///     The relocation's commit / linearisation point (§12.2): after the copy has landed every file at the new
///     folder, this makes the DB point there. It reuses the existing version-gated
///     <see cref="IAlbumEditStore.SaveAlbumEditAsync" /> — the same commit the synchronous save
///     used — carrying the album's <i>current</i> name/artist/year (a relocation changes neither) plus the new
///     track paths and directory. The optimistic version check is the guard (§9/§12.1); a lost race returns
///     <c>Failed</c> so the engine re-runs against a fresh version. Until this succeeds the pointer matches the
///     old folder, so playback keeps working there.
/// </summary>
internal sealed class AlbumPointerFlipNode(
    IAlbumReader albumReader,
    IMediaPoolService mediaPoolService,
    IAlbumEditStore albumEditStore,
    ILogger<AlbumPointerFlipNode> logger)
    : WorkflowNode<AlbumPointerFlipNodeIdentity, AlbumPointerFlipNodeParameters>
{

    public override async Task<WorkflowOutcome> StartAsync(
        IWorkflowNodeContext context, CancellationToken cancellationToken)
    {
        var album = await albumReader.GetAlbumByIdReadOnlyAsync(Parameters.AlbumId);
        if (album is null)
        {
            logger.LogError("Relocation pointer-flip: album {AlbumId} not found; faulting", Parameters.AlbumId);
            return WorkflowOutcome.Faulted;
        }

        // Tracks live directly in the album folder (as the old sync did), so each track's new location is the
        // target folder plus its file name.
        var targetDir = mediaPoolService.Resolve(album.MediaPoolId, Parameters.TargetDirRelative);
        var newRelativePaths = new Dictionary<TrackId, string>(album.Tracks.Count);
        var newAbsolutePaths = new List<string>(album.Tracks.Count);
        foreach (var track in album.Tracks)
        {
            var absolute = Path.Combine(targetDir, Path.GetFileName(track.FilePath));
            newRelativePaths[track.Id] = mediaPoolService.ToRelative(album.MediaPoolId, absolute);
            newAbsolutePaths.Add(absolute);
        }

        var outcome = await albumEditStore.SaveAlbumEditAsync(
            album.Id, album.Name, album.Artist, album.Year, newAbsolutePaths, [],
            newRelativePaths, album.Version, Parameters.TargetDirRelative, cancellationToken);

        return outcome switch
        {
            AlbumUpdateOutcome.Updated => WorkflowOutcome.Succeeded,
            // Another writer bumped the version mid-flight — re-run reloads a fresh version and retries.
            AlbumUpdateOutcome.Conflict => WorkflowOutcome.Failed,
            // The commit threw, or the album was deleted mid-flight: a retry would not change that.
            AlbumUpdateOutcome.Failed or AlbumUpdateOutcome.NotFound => WorkflowOutcome.Faulted,
            _ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, null)
        };
    }
}