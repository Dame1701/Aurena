// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Audora.Services.Subsonic;

/// <summary>Playlist summary used in Subsonic API responses.</summary>
public sealed record SubsonicPlaylistSummary(string Id, string Name, int SongCount);

/// <summary>
///     Provides playlist CRUD for the embedded Subsonic server.
///     Implemented by Playlist.Plugin and registered in DI.
/// </summary>
public interface ISubsonicPlaylistService
{
    /// <summary>Returns all playlists.</summary>
    Task<IReadOnlyList<SubsonicPlaylistSummary>> GetPlaylistsAsync();

    /// <summary>Creates a new playlist containing <paramref name="songIds" /> and returns its summary.</summary>
    Task<SubsonicPlaylistSummary> CreatePlaylistAsync(string name, IReadOnlyList<string> songIds);

    /// <summary>Appends <paramref name="songIdsToAdd" /> to an existing playlist.</summary>
    Task UpdatePlaylistAsync(string playlistId, IReadOnlyList<string> songIdsToAdd);

    /// <summary>Deletes a playlist by its Subsonic ID.</summary>
    Task DeletePlaylistAsync(string playlistId);
}
