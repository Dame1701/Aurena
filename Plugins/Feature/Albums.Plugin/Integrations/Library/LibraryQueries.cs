// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Repository;
using Aurena.Core.MediaLibrary;
using Microsoft.EntityFrameworkCore;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Integrations.Library;

// How the library is read: the shapes of the album and track queries the source runs. Nothing here executes
// a query or maps a result; that keeps the paging rules in one place and the source a list of delegations.
internal static class LibraryQueries
{
    // Albums with their tracks and artist, for the endpoints that return songs.
    public static IQueryable<Models.Album> AlbumsWithTracks(AlbumContext context)
        => context.Set<Models.Album>()
            .Include(a => a.Tracks)
            .Include(a => a.ArtistRef)
            .AsNoTracking();

    public static IQueryable<Models.Album> Albums(AlbumContext context)
        => context.Set<Models.Album>().AsNoTracking();

    // Summaries of a page of albums. The track count and durations are read in the database, so a list page
    // never materialises the track entities just to count them.
    public static IQueryable<AlbumSummaryRow> Summarise(IQueryable<Models.Album> albums)
        => albums.Select(a => new AlbumSummaryRow(
            a.Id,
            a.Name,
            a.ArtistRef!.Name,
            a.ArtistId,
            a.Tracks.Count,
            a.Tracks.Select(t => t.Duration).ToList(),
            a.Year,
            a.DateAdded,
            a.Genres,
            a.MbReleaseGroupId));

    public static IQueryable<Models.AlbumTrack> Tracks(AlbumContext context)
        => context.Set<Models.AlbumTrack>().AsNoTracking();

    // Year-range filter for the year list. Direction is applied separately by OrderForPaging; if both
    // bounds are given they are normalised low..high regardless of order.
    public static IQueryable<Models.Album> ApplyYearRange(
        IQueryable<Models.Album> query, int? fromYear, int? toYear)
    {
        if (fromYear is not null && toYear is not null)
        {
            var lo = (uint)Math.Min(fromYear.Value, toYear.Value);
            var hi = (uint)Math.Max(fromYear.Value, toYear.Value);
            return query.Where(a => a.Year >= lo && a.Year <= hi);
        }

        if (fromYear is not null)
        {
            var lo = (uint)fromYear.Value;
            return query.Where(a => a.Year >= lo);
        }

        if (toYear is not null)
        {
            var hi = (uint)toYear.Value;
            return query.Where(a => a.Year <= hi);
        }

        return query;
    }

    // Orders by the shared AlbumSortMode vocabulary, ending every ordering in the unique Id tiebreaker so
    // pages don't overlap or drop rows between requests.
    public static IQueryable<Models.Album> OrderForPaging(
        IQueryable<Models.Album> query, AlbumSortMode sort, bool descending)
    {
        return sort switch
        {
            AlbumSortMode.Artist => descending
                ? query.OrderByDescending(a => a.ArtistRef!.SortName).ThenByDescending(a => a.SortName)
                    .ThenBy(a => a.Id)
                : query.OrderBy(a => a.ArtistRef!.SortName).ThenBy(a => a.SortName).ThenBy(a => a.Id),
            AlbumSortMode.Year => descending
                ? query.OrderByDescending(a => a.Year).ThenBy(a => a.Id)
                : query.OrderBy(a => a.Year).ThenBy(a => a.Id),
            AlbumSortMode.DateAdded => descending
                ? query.OrderByDescending(a => a.DateAdded).ThenBy(a => a.Id)
                : query.OrderBy(a => a.DateAdded).ThenBy(a => a.Id),
            _ => descending
                ? query.OrderByDescending(a => a.SortName).ThenBy(a => a.Id)
                : query.OrderBy(a => a.SortName).ThenBy(a => a.Id)
        };
    }
}
