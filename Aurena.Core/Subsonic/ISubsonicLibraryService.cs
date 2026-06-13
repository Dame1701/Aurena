// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Core.Subsonic;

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
    int DurationSeconds,
    int TrackNumber,
    int DiscNumber,
    DateTime Created,
    IReadOnlyList<string> Genres,
    string? MusicBrainzId,
    long SizeBytes);

/// <summary>Album summary used in list-view Subsonic responses.</summary>
public sealed record SubsonicAlbumSummary(
    string Id,
    string Name,
    string Artist,
    string ArtistId,
    int SongCount,
    int DurationSeconds,
    uint Year,
    DateTime Created,
    IReadOnlyList<string> Genres,
    string? MusicBrainzId);

/// <summary>Artist entry used by the ID3 browsing endpoints (getArtists / getArtist).</summary>
public sealed record SubsonicArtist(string Id, string Name, int AlbumCount);

/// <summary>Genre entry with its album and song counts (getGenres).</summary>
public sealed record SubsonicGenre(string Name, int SongCount, int AlbumCount);

/// <summary>
///     Provides album, artist and track data for the embedded Subsonic server.
///     Implemented by Album.Plugin and registered in DI.
/// </summary>
public interface ISubsonicLibraryService
{
    /// <summary>
    ///     Returns a page of albums for getAlbumList2. <paramref name="type" /> follows the Subsonic
    ///     ordering vocabulary (alphabeticalByName, alphabeticalByArtist, newest, recent, frequent,
    ///     random, byYear, byGenre); unknown values fall back to alphabeticalByName.
    /// </summary>
    Task<IReadOnlyList<SubsonicAlbumSummary>> GetAlbumListAsync(
        string type, int size, int offset, string? genre = null, int? fromYear = null, int? toYear = null);

    /// <summary>Returns an album with its ordered songs, or <c>null</c> if not found.</summary>
    Task<(SubsonicAlbumSummary Album, IReadOnlyList<SubsonicSong> Songs)?> GetAlbumAsync(string albumId);

    /// <summary>
    ///     Returns paginated songs matching <paramref name="query" />.
    ///     An empty query returns all songs — the standard way AudioMuse-AI
    ///     enumerates a library via repeated <c>search3</c> calls with offset.
    /// </summary>
    Task<IReadOnlyList<SubsonicSong>> SearchSongsAsync(string query, int count, int offset);

    /// <summary>Returns albums whose name or artist matches <paramref name="query" /> (search2/search3).</summary>
    Task<IReadOnlyList<SubsonicAlbumSummary>> SearchAlbumsAsync(string query, int count, int offset);

    /// <summary>Returns artists whose name matches <paramref name="query" /> (search2/search3).</summary>
    Task<IReadOnlyList<SubsonicArtist>> SearchArtistsAsync(string query, int count, int offset);

    /// <summary>Returns a single song by its Subsonic ID, or <c>null</c> if not found.</summary>
    Task<SubsonicSong?> GetSongAsync(string songId);

    /// <summary>Returns every artist with an album count, for the getArtists ID3 index.</summary>
    Task<IReadOnlyList<SubsonicArtist>> GetArtistsAsync();

    /// <summary>Returns an artist and their albums (getArtist), or <c>null</c> if not found.</summary>
    Task<(SubsonicArtist Artist, IReadOnlyList<SubsonicAlbumSummary> Albums)?> GetArtistAsync(string artistId);

    /// <summary>Returns every genre with its album and song counts (getGenres).</summary>
    Task<IReadOnlyList<SubsonicGenre>> GetGenresAsync();

    /// <summary>Returns songs tagged with <paramref name="genre" /> (getSongsByGenre).</summary>
    Task<IReadOnlyList<SubsonicSong>> GetSongsByGenreAsync(string genre, int count, int offset);

    /// <summary>
    ///     Resolves a cover-art id (an album <c>al-</c>, artist <c>ar-</c>, or track <c>tr-</c> id) to an
    ///     on-disk artwork file path, or <c>null</c> if there is no artwork. The host streams the file.
    /// </summary>
    Task<string?> GetCoverArtPathAsync(string id);
}
