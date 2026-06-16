// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Aurena.Core.Subsonic;
using static Aurena.Subsonic.SubsonicFormat;

namespace Aurena.Subsonic;

// Pure projections from the library service's summaries onto the Subsonic wire DTOs. No I/O, no state —
// just the shape translation the handlers share.
internal static class SubsonicMappers
{
    public static SubsonicAlbumDto MapAlbum(SubsonicAlbumSummary a)
    {
        return new SubsonicAlbumDto
        {
            Id = a.Id,
            Name = a.Name,
            Artist = a.Artist,
            ArtistId = a.ArtistId,
            CoverArt = a.Id,
            SongCount = a.SongCount,
            Duration = a.DurationSeconds,
            Year = a.Year,
            Created = FormatDate(a.Created),
            Genres = MapGenres(a.Genres),
            Genre = a.Genres.FirstOrDefault(),
            MusicBrainzId = a.MusicBrainzId
        };
    }

    public static SubsonicSongDto MapSong(SubsonicSong s)
    {
        var suffix = Path.GetExtension(s.FilePath).TrimStart('.').ToLowerInvariant();
        return new SubsonicSongDto
        {
            Id = s.Id,
            Parent = s.AlbumId,
            IsDir = false,
            Title = s.Title,
            Artist = s.Artist,
            ArtistId = s.ArtistId,
            AlbumArtist = s.AlbumArtist,
            Album = s.Album,
            AlbumId = s.AlbumId,
            CoverArt = s.AlbumId,
            Year = s.Year,
            Track = s.TrackNumber,
            DiscNumber = s.DiscNumber,
            Duration = s.DurationSeconds,
            Size = s.SizeBytes,
            Suffix = suffix,
            ContentType = ContentTypeFor("." + suffix),
            Path = s.FilePath,
            Created = FormatDate(s.Created),
            Genres = MapGenres(s.Genres),
            Genre = s.Genres.FirstOrDefault(),
            MusicBrainzId = s.MusicBrainzId,
            IsVideo = false
        };
    }

    public static SubsonicArtistEntry MapArtistEntry(SubsonicArtist a)
    {
        return new SubsonicArtistEntry { Id = a.Id, Name = a.Name, CoverArt = a.Id, AlbumCount = a.AlbumCount };
    }

    public static SubsonicPlaylistDto MapPlaylistSummary(SubsonicPlaylistSummary p)
    {
        return new SubsonicPlaylistDto { Id = p.Id, Name = p.Name, SongCount = p.SongCount };
    }

    public static List<SubsonicIndexEntry> BuildIndex(IReadOnlyList<SubsonicArtist> artists)
    {
        return artists
            .GroupBy(a => IndexKeyFor(a.Name))
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new SubsonicIndexEntry(g.Key, g.Select(MapArtistEntry).ToArray()))
            .ToList();
    }

    private static IReadOnlyList<SubsonicItemGenre>? MapGenres(IReadOnlyList<string> genres)
    {
        return genres.Count > 0 ? genres.Select(g => new SubsonicItemGenre(g)).ToArray() : null;
    }

    private static string IndexKeyFor(string name)
    {
        var first = name.TrimStart().FirstOrDefault();
        return char.IsLetter(first) ? char.ToUpperInvariant(first).ToString() : "#";
    }
}
