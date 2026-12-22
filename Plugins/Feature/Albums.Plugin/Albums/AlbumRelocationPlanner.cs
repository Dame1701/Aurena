// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.TypedIds;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Albums;

// What a relocation needs, captured before the metadata save (which leaves the pointer on the old folder).
// The target folder is derived at submission from NewName/NewArtist.
internal sealed record AlbumRelocationPlan(
    AlbumId AlbumId,
    MediaPoolId MediaPoolId,
    string OldDirAbs,
    string PoolRoot,
    string NewName,
    string NewArtist,
    bool NameOrArtistChanged);

// The answer to "will saving this album's new name or artist move its folder, and can it?". Computed once,
// before anything is written, so the warning and the plan cannot disagree.
internal sealed record AlbumRelocationAssessment(
    bool FolderMoveWanted,
    string? AlbumDir,
    bool FolderMissing,
    AlbumRelocationPlan? Plan)
{
    public static AlbumRelocationAssessment NotWanted { get; } = new(false, null, false, null);
}

// Decides whether a rename should move the album's folder (the name or artist changed, or a sync was asked
// for) and, if the folder is there with files to move, plans it. Only looks: it touches nothing on disk.
internal sealed class AlbumRelocationPlanner(IMediaPoolService mediaPoolService)
{
    // The folder probing walks the album's files, which may sit on a network share, so it runs off the
    // caller's (UI) thread.
    public Task<AlbumRelocationAssessment> AssessAsync(
        Models.Album album,
        string newName,
        string newArtist,
        string oldName,
        string oldArtist,
        bool folderSyncRequested)
        => Task.Run(() => Assess(album, newName, newArtist, oldName, oldArtist, folderSyncRequested));

    private AlbumRelocationAssessment Assess(
        Models.Album album, string newName, string newArtist, string oldName, string oldArtist, bool folderSyncRequested)
    {
        var nameOrArtistChanged = newName != oldName || newArtist != oldArtist;
        if (!nameOrArtistChanged && !folderSyncRequested)
        {
            return AlbumRelocationAssessment.NotWanted;
        }

        var dir = mediaPoolService.Resolve(album.MediaPoolId, album.DirectoryPath) is { Length: > 0 } resolved
            ? resolved
            : null;
        var missing = dir is null || !Directory.Exists(dir);
        var plan = !missing
                   && Directory.EnumerateFiles(dir!, "*", SearchOption.AllDirectories).Any()
                   && mediaPoolService.GetById(album.MediaPoolId) is { } pool
            ? new AlbumRelocationPlan(
                album.Id, album.MediaPoolId, dir!, pool.RootPath, newName, newArtist, nameOrArtistChanged)
            : null;

        return new AlbumRelocationAssessment(true, dir, missing, plan);
    }
}
