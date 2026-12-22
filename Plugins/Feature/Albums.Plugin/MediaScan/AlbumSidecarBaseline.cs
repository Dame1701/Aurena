// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;

namespace Albums.Plugin.MediaScan;

// The album sidecar a folder gets the first time it is scanned: what most of its tracks' tags agree on, with
// the folder name and the parent folder (the artist) filling whatever the tags leave out.
internal static class AlbumSidecarBaseline
{
    public static AlbumSidecar From(IReadOnlyCollection<EmbeddedTags> tracks, string folderName, string fallbackArtist)
    {
        var year = MajorityYear(tracks);

        return new AlbumSidecar
        {
            ReleaseName = Majority(tracks.Select(t => t.Album)) ?? folderName,
            ArtistName = Majority(tracks.Select(t => t.Artist)) ?? fallbackArtist,
            ReleaseDate = year > 0 ? year.ToString() : string.Empty,
            OriginalReleaseDate = year > 0 ? year.ToString() : string.Empty,
            Genres = RankedGenres(tracks)
        };
    }

    private static string? Majority(IEnumerable<string> values)
        => values
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .GroupBy(v => v, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count())
            .Select(g => g.Key)
            .FirstOrDefault();

    private static uint MajorityYear(IEnumerable<EmbeddedTags> tracks)
        => tracks
            .Where(t => t.Year > 0)
            .GroupBy(t => t.Year)
            .OrderByDescending(g => g.Count())
            .Select(g => g.Key)
            .FirstOrDefault();

    private static List<string> RankedGenres(IEnumerable<EmbeddedTags> tracks)
        => tracks
            .SelectMany(t => t.Genres)
            .GroupBy(g => g, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count())
            .Select(g => g.Key)
            .ToList();
}
