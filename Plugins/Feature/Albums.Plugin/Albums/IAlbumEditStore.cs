// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Albums.Plugin.Albums;

// Persists a user's edit of an album. Every method stages and commits its own scope, because its callers
// (the editor and the relocation workflow) hold no unit of work of their own.
internal interface IAlbumEditStore
{
    Task UpdateTrackFilePathsAsync(IReadOnlyDictionary<TrackId, string> newRelativePaths,
        CancellationToken ct = default);

    // The album's current concurrency token, for a pre-save conflict check; null if it's gone.
    Task<Guid?> GetAlbumVersionAsync(AlbumId albumId);

    // The whole album edit — album fields, every track's details, and any moved file paths — committed as
    // one transaction under the album's optimistic-concurrency check, so a rejected or failed save can't
    // leave the album renamed but its tracks half-updated.
    Task<AlbumUpdateOutcome> SaveAlbumEditAsync(AlbumId albumId, string name, string artist, uint year,
        IReadOnlyList<string> absoluteTrackPaths, IReadOnlyList<TrackDetailUpdate> trackUpdates,
        IReadOnlyDictionary<TrackId, string>? newRelativePaths = null, Guid expectedVersion = default,
        string? directoryPath = null, CancellationToken ct = default);
}

// One track's staged detail edit, applied to the album's loaded track graph within SaveAlbumEditAsync.
internal sealed record TrackDetailUpdate(
    TrackId TrackId,
    string Name,
    int Index,
    int DiscNumber,
    string? MbRecordingId);

// Result of a concurrency-checked album metadata update.
internal enum AlbumUpdateOutcome
{
    Updated,

    // The album no longer exists (deleted while the edit was open).
    NotFound,

    // The write threw (a database or IO error); nothing was saved and the album still exists.
    Failed,

    // Another writer changed the album since the caller loaded it; the caller's write was rejected and
    // the library was reconciled to the current row.
    Conflict
}
