// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json.Serialization;
using System.Xml.Serialization;

namespace Subsonic.Plugin;

internal sealed record SubsonicEnvelope(
    [property: JsonPropertyName("subsonic-response")]
    SubsonicResponse SubsonicResponse);

internal sealed record SubsonicResponse
{
    public required string Status { get; init; }
    public required string Version { get; init; }

    // OpenSubsonic markers. Clients that see openSubsonic=true switch on the richer behaviour
    // (apiKey auth, extensions discovery, extra song/album fields) that makes fast sync work.
    public bool OpenSubsonic { get; init; } = true;
    public string Type { get; init; } = "aurena";
    public required string ServerVersion { get; init; }

    public SubsonicError? Error { get; init; }
    public SubsonicLicense? License { get; init; }
    public IReadOnlyList<SubsonicOpenExtension>? OpenSubsonicExtensions { get; init; }
    public SubsonicMusicFolders? MusicFolders { get; init; }
    public SubsonicScanStatus? ScanStatus { get; init; }
    public SubsonicAlbumList? AlbumList { get; init; }
    public SubsonicAlbumList2? AlbumList2 { get; init; }
    public SubsonicAlbumDto? Album { get; init; }
    public SubsonicSongDto? Song { get; init; }
    public SubsonicSearchResult2? SearchResult2 { get; init; }
    public SubsonicSearchResult3? SearchResult3 { get; init; }
    public SubsonicArtistsIndex? Artists { get; init; }
    public SubsonicArtistDto? Artist { get; init; }
    public SubsonicArtistInfo? ArtistInfo { get; init; }
    public SubsonicArtistInfo? ArtistInfo2 { get; init; }
    public SubsonicIndexes? Indexes { get; init; }
    public SubsonicDirectory? Directory { get; init; }
    public SubsonicGenres? Genres { get; init; }
    public SubsonicSongsByGenre? SongsByGenre { get; init; }
    public SubsonicStarred? Starred { get; init; }
    public SubsonicStarred? Starred2 { get; init; }
    public SubsonicPlaylists? Playlists { get; init; }
    public SubsonicPlaylistDto? Playlist { get; init; }
    public SubsonicUser? User { get; init; }
    public SubsonicNowPlaying? NowPlaying { get; init; }
    public SubsonicVideos? Videos { get; init; }
    public SubsonicBookmarks? Bookmarks { get; init; }
    public SubsonicPlayQueue? PlayQueue { get; init; }
}

internal sealed record SubsonicError(int Code, string Message);

// The remote client's saved play queue (savePlayQueue/getPlayQueue): the ordered songs, the current song id
// and playback position (ms), plus who saved it and when — everything a client needs to resume where it left
// off on another device.
internal sealed record SubsonicPlayQueue
{
    public IReadOnlyList<SubsonicSongDto> Entry { get; init; } = [];
    public string? Current { get; init; }
    public long Position { get; init; }
    public string Username { get; init; } = string.Empty;
    public string Changed { get; init; } = string.Empty;
    public string ChangedBy { get; init; } = string.Empty;
}

internal sealed record SubsonicLicense(bool Valid, string Email);

internal sealed record SubsonicOpenExtension(string Name, IReadOnlyList<int> Versions);

internal sealed record SubsonicMusicFolders(IReadOnlyList<SubsonicMusicFolder> MusicFolder);

internal sealed record SubsonicMusicFolder(int Id, string Name);

internal sealed record SubsonicScanStatus(bool Scanning, int? Count);

internal sealed record SubsonicAlbumList(IReadOnlyList<SubsonicAlbumDto> Album);

internal sealed record SubsonicAlbumList2(IReadOnlyList<SubsonicAlbumDto> Album);

internal sealed record SubsonicAlbumDto
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public string Artist { get; init; } = string.Empty;
    public string ArtistId { get; init; } = string.Empty;
    public string CoverArt { get; init; } = string.Empty;
    public int SongCount { get; init; }
    public int Duration { get; init; }
    public uint Year { get; init; }
    public string? Created { get; init; }

    // Inline OpenSubsonic list: <genres><genre name="Rock"/></genres> in XML, [{name}] in JSON.
    [XmlArrayItem("genre")]
    public IReadOnlyList<SubsonicItemGenre>? Genres { get; init; }
    public string? Genre { get; init; }
    public string? MusicBrainzId { get; init; }
    public IReadOnlyList<SubsonicSongDto>? Song { get; init; }
}

// OpenSubsonic represents the genres array as objects, not bare strings: [{ "name": "Rock" }].
internal sealed record SubsonicItemGenre(string Name);

internal sealed record SubsonicSongDto
{
    public required string Id { get; init; }
    public string Parent { get; init; } = string.Empty;
    public bool IsDir { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Artist { get; init; } = string.Empty;
    public string ArtistId { get; init; } = string.Empty;
    public string AlbumArtist { get; init; } = string.Empty;
    public string Album { get; init; } = string.Empty;
    public string AlbumId { get; init; } = string.Empty;
    public string CoverArt { get; init; } = string.Empty;
    public uint Year { get; init; }
    public int Track { get; init; }
    public int DiscNumber { get; init; }
    public int Duration { get; init; }
    public long Size { get; init; }
    public string Suffix { get; init; } = string.Empty;
    public string ContentType { get; init; } = string.Empty;
    public string Path { get; init; } = string.Empty;
    public string? Created { get; init; }
    public string Type { get; init; } = "music";

    // Inline OpenSubsonic list: <genres><genre name="Rock"/></genres> in XML, [{name}] in JSON.
    [XmlArrayItem("genre")]
    public IReadOnlyList<SubsonicItemGenre>? Genres { get; init; }
    public string? Genre { get; init; }
    public string? MusicBrainzId { get; init; }
    public bool IsVideo { get; init; }

    // Per-user library state. Both are omitted when null (JSON WhenWritingNull; XML skips null scalars):
    // "starred" is the ISO time the track was favourited, present only for a favourited track; "userRating"
    // is the 1–5 rating, present only when rated. Clients render the filled star / rating from these.
    public string? Starred { get; init; }
    public int? UserRating { get; init; }
}

internal sealed record SubsonicSearchResult2
{
    public IReadOnlyList<SubsonicArtistEntry> Artist { get; init; } = [];
    public IReadOnlyList<SubsonicAlbumDto> Album { get; init; } = [];
    public IReadOnlyList<SubsonicSongDto> Song { get; init; } = [];
}

internal sealed record SubsonicSearchResult3
{
    public IReadOnlyList<SubsonicArtistEntry> Artist { get; init; } = [];
    public IReadOnlyList<SubsonicAlbumDto> Album { get; init; } = [];
    public IReadOnlyList<SubsonicSongDto> Song { get; init; } = [];
}

internal sealed record SubsonicArtistEntry
{
    public required string Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string CoverArt { get; init; } = string.Empty;
    public int AlbumCount { get; init; }
}

internal sealed record SubsonicArtistsIndex(IReadOnlyList<SubsonicIndexEntry> Index);

internal sealed record SubsonicIndexEntry(string Name, IReadOnlyList<SubsonicArtistEntry> Artist);

internal sealed record SubsonicArtistDto
{
    public required string Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string CoverArt { get; init; } = string.Empty;
    public int AlbumCount { get; init; }
    public IReadOnlyList<SubsonicAlbumDto> Album { get; init; } = [];
}

// getArtistInfo / getArtistInfo2 payload: artist biography, external links, images and similar artists.
// Aurena holds none of this metadata, so every field is optional and a bare <artistInfo2/> is a valid,
// spec-compliant response — enough to stop clients (DSub) erroring on a 404 when they request it. The
// same shape serves both endpoints; the "2" variant is the ID3 form a modern client uses.
internal sealed record SubsonicArtistInfo
{
    public string? Biography { get; init; }
    public string? MusicBrainzId { get; init; }
    public string? LastFmUrl { get; init; }
    public string? SmallImageUrl { get; init; }
    public string? MediumImageUrl { get; init; }
    public string? LargeImageUrl { get; init; }
    public IReadOnlyList<SubsonicArtistEntry> SimilarArtist { get; init; } = [];
}

internal sealed record SubsonicIndexes
{
    public long LastModified { get; init; }
    public bool IgnoredArticles { get; init; }
    public IReadOnlyList<SubsonicIndexEntry> Index { get; init; } = [];
}

internal sealed record SubsonicDirectory
{
    public required string Id { get; init; }
    public string Parent { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public IReadOnlyList<SubsonicSongDto> Child { get; init; } = [];
}

internal sealed record SubsonicGenres(IReadOnlyList<SubsonicGenreDto> Genre);

internal sealed record SubsonicGenreDto
{
    // Classic Subsonic carries the genre name as the <genre> element's text content, not an attribute:
    // <genre songCount=".." albumCount="..">Rock</genre>. JSON keeps it as the "value" member.
    [XmlText]
    public required string Value { get; init; }
    public int SongCount { get; init; }
    public int AlbumCount { get; init; }
}

internal sealed record SubsonicSongsByGenre(IReadOnlyList<SubsonicSongDto> Song);

internal sealed record SubsonicStarred
{
    public IReadOnlyList<SubsonicArtistEntry> Artist { get; init; } = [];
    public IReadOnlyList<SubsonicAlbumDto> Album { get; init; } = [];
    public IReadOnlyList<SubsonicSongDto> Song { get; init; } = [];
}

internal sealed record SubsonicPlaylists(IReadOnlyList<SubsonicPlaylistDto> Playlist);

internal sealed record SubsonicPlaylistDto
{
    public required string Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public int SongCount { get; init; }
    public int Duration { get; init; }
    public string Owner { get; init; } = string.Empty;
    public bool Public { get; init; } = true;
    public IReadOnlyList<SubsonicSongDto>? Entry { get; init; }
}

internal sealed record SubsonicUser
{
    public required string Username { get; init; }
    public bool ScrobblingEnabled { get; init; } = true;
    public bool AdminRole { get; init; }
    public bool SettingsRole { get; init; } = true;
    public bool DownloadRole { get; init; } = true;
    public bool UploadRole { get; init; }
    public bool PlaylistRole { get; init; } = true;
    public bool CoverArtRole { get; init; } = true;
    public bool CommentRole { get; init; }
    public bool PodcastRole { get; init; }
    public bool StreamRole { get; init; } = true;
    public bool JukeboxRole { get; init; }
    public bool ShareRole { get; init; }
    public IReadOnlyList<int> Folder { get; init; } = [1];
}

internal sealed record SubsonicNowPlaying(IReadOnlyList<SubsonicSongDto> Entry);

internal sealed record SubsonicVideos(IReadOnlyList<SubsonicSongDto> Video);

internal sealed record SubsonicBookmarks(IReadOnlyList<SubsonicSongDto> Bookmark);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(SubsonicEnvelope))]
internal partial class SubsonicJsonContext : JsonSerializerContext;