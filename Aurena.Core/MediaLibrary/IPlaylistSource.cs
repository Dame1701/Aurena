// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Core.MediaLibrary;

/// <summary>Playlist summary (header + song count).</summary>
public sealed record PlaylistSummary(string Id, string Name, int SongCount);

/// <summary>
///     A playlist with its ordered song ids. The consumer resolves each id to a full song via
///     <see cref="ILibrarySource.GetSongAsync" />, so the rich song mapping lives in one place and
///     unresolvable ids (e.g. from a source other than the library) are simply skipped.
/// </summary>
public sealed record PlaylistDetail(
    string Id,
    string Name,
    int SongCount,
    IReadOnlyList<string> SongIds);

/// <summary>
///     A read/write seam over a plugin's playlists, decoupled from how it is consumed (today the embedded
///     Subsonic server). Song ids are opaque library-source ids; resolving them to songs is the consumer's
///     job via <see cref="ILibrarySource" />.
/// </summary>
public interface IPlaylistSource
{
    /// <summary>Returns all playlists.</summary>
    Task<IReadOnlyList<PlaylistSummary>> GetPlaylistsAsync();

    /// <summary>Returns a single playlist with its ordered song ids, or <c>null</c> if not found.</summary>
    Task<PlaylistDetail?> GetPlaylistAsync(string playlistId);

    /// <summary>
    ///     Creates a new playlist containing <paramref name="songIds" /> (opaque ids owned by
    ///     <paramref name="sourceId" />) and returns its summary.
    /// </summary>
    Task<PlaylistSummary> CreatePlaylistAsync(SourceId sourceId, string name, IReadOnlyList<string> songIds);

    /// <summary>
    ///     Appends <paramref name="songIdsToAdd" /> (opaque ids owned by <paramref name="sourceId" />) to an
    ///     existing playlist.
    /// </summary>
    Task UpdatePlaylistAsync(SourceId sourceId, string playlistId, IReadOnlyList<string> songIdsToAdd);

    /// <summary>Deletes a playlist by its id.</summary>
    Task DeletePlaylistAsync(string playlistId);
}