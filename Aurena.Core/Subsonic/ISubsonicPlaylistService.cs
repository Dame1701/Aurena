// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Core.Subsonic;

/// <summary>Playlist summary used in Subsonic API responses.</summary>
public sealed record SubsonicPlaylistSummary(string Id, string Name, int SongCount);

/// <summary>
///     A playlist with its ordered song ids. The host resolves each id to a full song via
///     <see cref="ISubsonicLibraryService.GetSongAsync" />, so the rich song mapping lives in one place
///     and unresolvable ids (e.g. from a source other than the album library) are simply skipped.
/// </summary>
public sealed record SubsonicPlaylistDetail(
    string Id,
    string Name,
    int SongCount,
    IReadOnlyList<string> SongIds);

/// <summary>
///     Provides playlist CRUD for the embedded Subsonic server.
///     Implemented by Aurena.Playlists and registered in DI.
/// </summary>
public interface ISubsonicPlaylistService
{
    /// <summary>Returns all playlists.</summary>
    Task<IReadOnlyList<SubsonicPlaylistSummary>> GetPlaylistsAsync();

    /// <summary>Returns a single playlist with its ordered song ids, or <c>null</c> if not found.</summary>
    Task<SubsonicPlaylistDetail?> GetPlaylistAsync(string playlistId);

    /// <summary>Creates a new playlist containing <paramref name="songIds" /> and returns its summary.</summary>
    Task<SubsonicPlaylistSummary> CreatePlaylistAsync(string name, IReadOnlyList<string> songIds);

    /// <summary>Appends <paramref name="songIdsToAdd" /> to an existing playlist.</summary>
    Task UpdatePlaylistAsync(string playlistId, IReadOnlyList<string> songIdsToAdd);

    /// <summary>Deletes a playlist by its Subsonic ID.</summary>
    Task DeletePlaylistAsync(string playlistId);
}