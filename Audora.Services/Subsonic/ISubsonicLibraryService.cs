// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Audora.Services.Subsonic;

/// <summary>
///     Song DTO used in Subsonic API responses. Keeps the server layer decoupled
///     from plugin-specific models such as <c>Album.Plugin.Models.Album</c>.
/// </summary>
public sealed record SubsonicSong(
    string Id,
    string Title,
    string Artist,
    string ArtistId,
    string AlbumArtist,
    string Album,
    string AlbumId,
    string FilePath,
    uint Year,
    int DurationSeconds);

/// <summary>Album summary used in list-view Subsonic responses.</summary>
public sealed record SubsonicAlbumSummary(
    string Id,
    string Name,
    string Artist,
    int SongCount,
    int DurationSeconds,
    uint Year);

/// <summary>
///     Provides album and track data for the embedded Subsonic server.
///     Implemented by Album.Plugin and registered in DI.
/// </summary>
public interface ISubsonicLibraryService
{
    /// <summary>Returns a page of albums ordered alphabetically by name.</summary>
    Task<IReadOnlyList<SubsonicAlbumSummary>> GetAlbumListAsync(
        int size, int offset, string? musicFolderId = null);

    /// <summary>Returns an album with its ordered songs, or <c>null</c> if not found.</summary>
    Task<(SubsonicAlbumSummary Album, IReadOnlyList<SubsonicSong> Songs)?> GetAlbumAsync(string albumId);

    /// <summary>
    ///     Returns paginated songs matching <paramref name="query" />.
    ///     An empty query returns all songs — the standard way AudioMuse-AI
    ///     enumerates a library via repeated <c>search3</c> calls with offset.
    /// </summary>
    Task<IReadOnlyList<SubsonicSong>> SearchSongsAsync(string query, int count, int offset);

    /// <summary>Returns a single song by its Subsonic ID, or <c>null</c> if not found.</summary>
    Task<SubsonicSong?> GetSongAsync(string songId);
}
