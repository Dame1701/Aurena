// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Core.MediaLibrary;

/// <summary>Song DTO returned by a library source, decoupled from any plugin-specific entity.</summary>
public sealed record LibrarySong(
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

/// <summary>Album summary used in list views.</summary>
public sealed record LibraryAlbum(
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

/// <summary>Artist entry with its album count.</summary>
public sealed record LibraryArtist(string Id, string Name, int AlbumCount);

/// <summary>Genre entry with its album and song counts.</summary>
public sealed record LibraryGenre(string Name, int SongCount, int AlbumCount);

/// <summary>
///     A read seam over a plugin's album/artist/track library, decoupled from how it is consumed (today the
///     embedded Subsonic server; tomorrow whatever else needs to browse the library). Implementations page
///     in their backing store rather than loading the whole library per call, so a client syncing a large
///     collection stays O(N). Cover-art ids and ordering are expressed in neutral terms — the consumer owns
///     any protocol-specific translation.
/// </summary>
public interface ILibrarySource
{
    /// <summary>
    ///     The source that owns this library — the same discriminator its tracks carry
    ///     (<see cref="Aurena.Core.Abstractions.ITrackSource.SourceId" />). Lets a consumer act on the
    ///     library's tracks (e.g. rate one) without naming the owning plugin.
    /// </summary>
    SourceId SourceId { get; }

    /// <summary>
    ///     A short human-readable label for this library (e.g. "Albums", "Retro"). A consumer that presents
    ///     several sources as distinct top-level libraries uses it to name them — the Subsonic server maps it
    ///     to a music folder.
    /// </summary>
    string DisplayName { get; }

    /// <summary>
    ///     Returns a page of albums ordered by <paramref name="sort" /> / <paramref name="descending" />.
    ///     <paramref name="fromYear" /> / <paramref name="toYear" /> bound a year range (used with
    ///     <see cref="AlbumSortMode.Year" />).
    /// </summary>
    Task<IReadOnlyList<LibraryAlbum>> GetAlbumListAsync(
        AlbumSortMode sort, bool descending, int size, int offset, int? fromYear = null, int? toYear = null);

    /// <summary>Returns a page of albums tagged with <paramref name="genre" />.</summary>
    Task<IReadOnlyList<LibraryAlbum>> GetAlbumsByGenreAsync(string genre, int size, int offset);

    /// <summary>Returns a random sample of up to <paramref name="size" /> albums.</summary>
    Task<IReadOnlyList<LibraryAlbum>> GetRandomAlbumsAsync(int size);

    /// <summary>Returns an album with its ordered songs, or <c>null</c> if not found.</summary>
    Task<(LibraryAlbum Album, IReadOnlyList<LibrarySong> Songs)?> GetAlbumAsync(string albumId);

    /// <summary>
    ///     Returns paginated songs matching <paramref name="query" />. An empty query returns all songs —
    ///     the standard way a client enumerates a library via repeated paged calls.
    /// </summary>
    Task<IReadOnlyList<LibrarySong>> SearchSongsAsync(string query, int count, int offset);

    /// <summary>Returns albums whose name or artist matches <paramref name="query" />.</summary>
    Task<IReadOnlyList<LibraryAlbum>> SearchAlbumsAsync(string query, int count, int offset);

    /// <summary>Returns artists whose name matches <paramref name="query" />.</summary>
    Task<IReadOnlyList<LibraryArtist>> SearchArtistsAsync(string query, int count, int offset);

    /// <summary>Returns a single song by its id, or <c>null</c> if not found.</summary>
    Task<LibrarySong?> GetSongAsync(string songId);

    /// <summary>Returns every artist with an album count.</summary>
    Task<IReadOnlyList<LibraryArtist>> GetArtistsAsync();

    /// <summary>Returns an artist and their albums, or <c>null</c> if not found.</summary>
    Task<(LibraryArtist Artist, IReadOnlyList<LibraryAlbum> Albums)?> GetArtistAsync(string artistId);

    /// <summary>Returns every genre with its album and song counts.</summary>
    Task<IReadOnlyList<LibraryGenre>> GetGenresAsync();

    /// <summary>Returns songs tagged with <paramref name="genre" />.</summary>
    Task<IReadOnlyList<LibrarySong>> GetSongsByGenreAsync(string genre, int count, int offset);

    /// <summary>
    ///     Resolves a cover-art id (an album <c>al-</c>, artist <c>ar-</c>, or track <c>tr-</c> id) to an
    ///     on-disk artwork file path, or <c>null</c> if there is no artwork. The consumer streams the file.
    /// </summary>
    Task<string?> GetCoverArtPathAsync(string id);
}