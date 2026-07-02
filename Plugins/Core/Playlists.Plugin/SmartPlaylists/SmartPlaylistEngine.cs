// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Playlists.Plugin.Data.Repository;

namespace Playlists.Plugin.SmartPlaylists;

// Executes a definition as one SQL query over the facet read model: read Rating straight off the index
// row (denormalised in from the kernel rating store) and LEFT JOIN the play-history table, apply the
// translated predicate, sort and limit, then project to lightweight keys (resolution to playable tracks
// happens later through ITrackSource). Count ignores the limit so the preview reports total matches;
// Execute/Preview apply it.
internal sealed class SmartPlaylistEngine(
    IServiceScopeFactory scopeFactory,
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
        using var scope = scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PlaylistContext>();
        return await Filtered(context, definition).CountAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<SmartTrackRow>> ExecuteAsync(
        SmartPlaylistDefinition definition, CancellationToken cancellationToken = default)
    {
        Validate(definition);
        using var scope = scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PlaylistContext>();

        var query = ApplySorts(Filtered(context, definition), definition.Sorts)
            .Take(ResolveLimit(definition.MaxTracks));

        var rows = await query
            .Select(x => new
            {
                x.SourceId,
                x.TrackId,
                x.Name,
                x.ArtistName,
                x.AlbumName,
                x.DurationTicks
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.ConvertAll(r =>
            new SmartTrackRow(r.SourceId, r.TrackId.ToString(), r.Name, r.ArtistName, r.AlbumName, r.DurationTicks));
    }

    public async Task<IReadOnlyList<SmartPreviewRow>> PreviewAsync(
        SmartPlaylistDefinition definition, int take, CancellationToken cancellationToken = default)
    {
        Validate(definition);
        using var scope = scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PlaylistContext>();

        var limit = definition.MaxTracks is { } max ? Math.Min(max, take) : take;
        var query = ApplySorts(Filtered(context, definition), definition.Sorts).Take(limit);

        return await query
            .Select(x => new SmartPreviewRow(x.Name, x.ArtistName, x.AlbumName))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<string>> GetGenresAsync(CancellationToken cancellationToken = default)
    {
        using var scope = scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PlaylistContext>();
        return await context.TrackGenres
            .AsNoTracking()
            .Select(g => g.Genre)
            .Distinct()
            .OrderBy(g => g)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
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

    private IQueryable<TrackQueryRow> Filtered(PlaylistContext context, SmartPlaylistDefinition definition)
    {
        // Filter over the index entity first, with genre/play-history as correlated subqueries (rating is a
        // column on the index row now), so the predicate is a single translatable SQL statement. Then LEFT
        // JOIN play history in for the projection the sort and preview read from.
        var sources = new QuerySources(
            context.TrackGenres.AsNoTracking(),
            context.TrackPlayHistory.AsNoTracking());
        var predicate = translator.Translate(definition.Root, sources, DateTime.UtcNow);

        var index = context.TrackIndex.AsNoTracking();
        if (predicate is not null)
        {
            index = index.Where(predicate);
        }

        return
            from i in index
            join p in context.TrackPlayHistory.AsNoTracking()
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
                Rating = i.Rating,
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