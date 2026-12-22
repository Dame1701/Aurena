// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Linq.Expressions;
using System.Reflection;
using Aurena.Core.TrackIndex;
using Microsoft.EntityFrameworkCore;

namespace Playlists.Plugin.SmartPlaylists;

// Executes a definition as one SQL query over the kernel facet read model, read through ITrackFacetReader:
// apply the translated predicate over the facet rows, LEFT JOIN the rating (TrackRating) and play-history
// tables, sort and limit, then project to lightweight keys (resolution to playable tracks happens later
// through ITrackSource). Count ignores the limit so the preview reports total matches; Execute/Preview
// apply it.
internal sealed class SmartPlaylistEngine(
    ITrackFacetReader reader,
    SmartPlaylistValidator validator,
    QueryTranslator translator) : ISmartPlaylistEngine
{
    // Hard ceiling on the materialized result, applied even when a definition sets no MaxTracks (or a
    // larger one). Playback and the UI can't consume an unbounded set, and a broad definition over a large
    // library would otherwise build the whole matching set into memory on every open/refresh. ~600 hours of
    // audio — beyond any listening session — while keeping the row set bounded. CountAsync still reports the
    // true total, so a caller can surface "showing first N of M".
    private const int MaxMaterializedTracks = 10_000;

    public async Task<int> CountAsync(SmartPlaylistDefinition definition, CancellationToken cancellationToken = default)
    {
        Validate(definition);
        return await reader.ReadAsync(
            (sources, ct) => Filtered(sources, definition).CountAsync(ct), cancellationToken);
    }

    public async Task<IReadOnlyList<SmartTrackRow>> ExecuteAsync(
        SmartPlaylistDefinition definition, CancellationToken cancellationToken = default)
    {
        Validate(definition);

        var rows = await reader.ReadAsync(async (sources, ct) =>
        {
            var query = ApplySorts(Filtered(sources, definition), definition.Sorts)
                .Take(ResolveLimit(definition.MaxTracks));

            return await query
                .Select(x => new
                {
                    x.SourceId,
                    x.TrackId,
                    x.Name,
                    x.ArtistName,
                    x.AlbumName,
                    x.DurationTicks
                })
                .ToListAsync(ct);
        }, cancellationToken);

        return rows.ConvertAll(r =>
            new SmartTrackRow(r.SourceId, r.TrackId.ToString(), r.Name, r.ArtistName, r.AlbumName, r.DurationTicks));
    }

    public async Task<IReadOnlyList<SmartPreviewRow>> PreviewAsync(
        SmartPlaylistDefinition definition, int take, CancellationToken cancellationToken = default)
    {
        Validate(definition);

        var limit = definition.MaxTracks is { } max ? Math.Min(max, take) : take;

        return await reader.ReadAsync(async (sources, ct) =>
        {
            var query = ApplySorts(Filtered(sources, definition), definition.Sorts).Take(limit);
            return (IReadOnlyList<SmartPreviewRow>)await query
                .Select(x => new SmartPreviewRow(x.Name, x.ArtistName, x.AlbumName))
                .ToListAsync(ct);
        }, cancellationToken);
    }

    public async Task<IReadOnlyList<string>> GetGenresAsync(CancellationToken cancellationToken = default)
    {
        return await reader.ReadAsync(async (sources, ct) =>
            (IReadOnlyList<string>)await sources.Genres
                .Select(g => g.Genre)
                .Distinct()
                .OrderBy(g => g)
                .ToListAsync(ct), cancellationToken);
    }

    private void Validate(SmartPlaylistDefinition definition)
    {
        var result = validator.Validate(definition);
        if (!result.IsValid)
        {
            throw new ArgumentException(
                $@"Invalid smart playlist definition: {string.Join("; ", result.Errors)}", nameof(definition));
        }
    }

    private IQueryable<TrackQueryRow> Filtered(ITrackFacetSources sources, SmartPlaylistDefinition definition)
    {
        // Filter over the facet rows first, with rating/genre/play-history as correlated subqueries, so the
        // predicate is a single translatable SQL statement. Then LEFT JOIN rating and play history in for
        // the projection the sort and preview read from.
        var querySources = new QuerySources(sources.Genres, sources.Plays, sources.Ratings);
        var predicate = translator.Translate(definition.Root, querySources, DateTime.UtcNow);

        var index = sources.Tracks;
        if (predicate is not null)
        {
            index = index.Where(predicate);
        }

        return
            from i in index
            join p in sources.Plays
                on new
                {
                    i.SourceId,
                    i.TrackId
                } equals new
                {
                    p.SourceId,
                    p.TrackId
                } into plays
            from p in plays.DefaultIfEmpty()
            join r in sources.Ratings
                on new
                {
                    i.SourceId,
                    i.TrackId
                } equals new
                {
                    r.SourceId,
                    r.TrackId
                } into ratings
            from r in ratings.DefaultIfEmpty()
            select new TrackQueryRow
            {
                SourceId = i.SourceId,
                TrackId = i.TrackId,
                Name = i.Name,
                AlbumName = i.AlbumName,
                ArtistName = i.ArtistName,
                DurationTicks = i.DurationTicks,
                DateAddedUtc = i.DateAddedUtc,
                TrackType = i.TrackType,
                Rating = r != null ? r.Rating : 0,
                PlayCount = p != null ? p.PlayCount : 0,
                LastPlayedUtc = p != null ? p.LastPlayedUtc : null
            };
    }

    // The number of rows to materialize: a definition's MaxTracks, clamped down to the hard ceiling, or the
    // ceiling itself when the definition is uncapped. internal so the boundary is unit-tested without
    // seeding ten thousand rows.
    internal static int ResolveLimit(int? maxTracks)
        => maxTracks is { } max ? Math.Min(max, MaxMaterializedTracks) : MaxMaterializedTracks;

    private static IQueryable<TrackQueryRow> ApplySorts(
        IQueryable<TrackQueryRow> query, IReadOnlyList<SortDefinition> sorts)
    {
        IOrderedQueryable<TrackQueryRow>? ordered = null;
        foreach (var sort in sorts)
        {
            var member = SortMember(sort.Property);
            if (member is null)
            {
                continue;
            }

            ordered = ApplyOrder(ordered ?? query, member, sort.Descending, ordered is null);
        }

        // Always finish on the primary key so the order is fully deterministic. Without it a Take (a
        // MaxTracks cap or a preview limit) over an unsorted — or non-unique-sorted — set returns an
        // arbitrary subset that can differ from run to run.
        ordered = ApplyOrder(
            ordered ?? query, nameof(TrackQueryRow.SourceId), false, ordered is null);
        ordered = ApplyOrder(ordered, nameof(TrackQueryRow.TrackId), false, false);

        return ordered;
    }

    // Genre has no scalar column to sort on; other properties map to their row member.
    private static string? SortMember(TrackProperty property)
    {
        return property switch
        {
            TrackProperty.TrackName => nameof(TrackQueryRow.Name),
            TrackProperty.AlbumName => nameof(TrackQueryRow.AlbumName),
            TrackProperty.ArtistName => nameof(TrackQueryRow.ArtistName),
            TrackProperty.Duration => nameof(TrackQueryRow.DurationTicks),
            TrackProperty.Rating => nameof(TrackQueryRow.Rating),
            TrackProperty.PlayCount => nameof(TrackQueryRow.PlayCount),
            TrackProperty.LastPlayed => nameof(TrackQueryRow.LastPlayedUtc),
            TrackProperty.DateAdded => nameof(TrackQueryRow.DateAddedUtc),
            _ => null
        };
    }

    private static IOrderedQueryable<TrackQueryRow> ApplyOrder(
        IQueryable<TrackQueryRow> query, string memberName, bool descending, bool first)
    {
        var parameter = Expression.Parameter(typeof(TrackQueryRow), "x");
        var member = Expression.Property(parameter, memberName);
        var keySelector = Expression.Lambda(member, parameter);

        var methodName = (first, descending) switch
        {
            (true, false) => nameof(Queryable.OrderBy),
            (true, true) => nameof(Queryable.OrderByDescending),
            (false, false) => nameof(Queryable.ThenBy),
            (false, true) => nameof(Queryable.ThenByDescending)
        };

        var method = typeof(Queryable).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .First(m => m.Name == methodName && m.GetParameters().Length == 2)
            .MakeGenericMethod(typeof(TrackQueryRow), member.Type);

        return (IOrderedQueryable<TrackQueryRow>)method.Invoke(null, [query, keySelector])!;
    }
}