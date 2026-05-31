// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Audora.Subsonic;

internal sealed record SubsonicEnvelope(
    [property: JsonPropertyName("subsonic-response")]
    SubsonicResponse SubsonicResponse);

internal sealed record SubsonicResponse
{
    public required string Status { get; init; }
    public required string Version { get; init; }
    public SubsonicError? Error { get; init; }
    public SubsonicMusicFolders? MusicFolders { get; init; }
    public SubsonicAlbumList2? AlbumList2 { get; init; }
    public SubsonicAlbumDto? Album { get; init; }
    public SubsonicSongDto? Song { get; init; }
    public SubsonicSearchResult3? SearchResult3 { get; init; }
    public SubsonicPlaylists? Playlists { get; init; }
    public SubsonicPlaylistDto? Playlist { get; init; }
}

internal sealed record SubsonicError(int Code, string Message);

internal sealed record SubsonicMusicFolders(IReadOnlyList<SubsonicMusicFolder> MusicFolder);

internal sealed record SubsonicMusicFolder(int Id, string Name);

internal sealed record SubsonicAlbumList2(IReadOnlyList<SubsonicAlbumDto> Album);

internal sealed record SubsonicAlbumDto
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public string Artist { get; init; } = string.Empty;
    public string ArtistId { get; init; } = string.Empty;
    public int SongCount { get; init; }
    public int Duration { get; init; }
    public uint Year { get; init; }
    public IReadOnlyList<SubsonicSongDto>? Song { get; init; }
}

internal sealed record SubsonicSongDto
{
    public required string Id { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Artist { get; init; } = string.Empty;
    public string ArtistId { get; init; } = string.Empty;
    public string AlbumArtist { get; init; } = string.Empty;
    public string Album { get; init; } = string.Empty;
    public string AlbumId { get; init; } = string.Empty;
    public uint Year { get; init; }
    public int Duration { get; init; }
    public string Path { get; init; } = string.Empty;
    public bool IsVideo { get; init; }
}

internal sealed record SubsonicSearchResult3
{
    public IReadOnlyList<string> Artist { get; init; } = [];
    public IReadOnlyList<SubsonicAlbumDto> Album { get; init; } = [];
    public IReadOnlyList<SubsonicSongDto> Song { get; init; } = [];
}

internal sealed record SubsonicPlaylists(IReadOnlyList<SubsonicPlaylistDto> Playlist);

internal sealed record SubsonicPlaylistDto(string Id, string Name, int SongCount);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(SubsonicEnvelope))]
internal partial class SubsonicJsonContext : JsonSerializerContext;
