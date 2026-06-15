// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Linq.Expressions;
using System.Reflection;
using Aurena.Core.Models;
using Aurena.Core.SmartPlaylists;

namespace Aurena.Infrastructure.SmartPlaylists;

// The query sources the translator correlates against when building a predicate over a single index
// row (genres, ratings and play history each live in their own table, linked softly by SourceId+TrackId).
internal sealed record QuerySources(
    IQueryable<TrackGenreEntity> Genres,
    IQueryable<TrackRating> Ratings,
    IQueryable<TrackPlayHistoryEntity> Plays);

// Walks a RuleGroup tree into one EF-translatable predicate over TrackIndexEntity. Children combine with
// AND/OR; nested groups recurse; all leaves share one row parameter so they compose without rebinding.
// The cross-cutting facets (rating, play count, last played, genre) are correlated subqueries over their
// own tables rather than columns, so the predicate stays a single SQL statement with no client
// evaluation. Relative dates resolve against the supplied "now" so a saved definition re-runs with a
// moving window. Text comparisons are lower-cased for case-insensitive matching.
internal sealed class QueryTranslator(ITrackPropertyCatalog catalog)
{
    private static readonly MethodInfo StringToLower =
        typeof(string).GetMethod(nameof(string.ToLower), Type.EmptyTypes)!;

    private static readonly MethodInfo StringContains =
        typeof(string).GetMethod(nameof(string.Contains), [typeof(string)])!;

    private static readonly MethodInfo StringStartsWith =
        typeof(string).GetMethod(nameof(string.StartsWith), [typeof(string)])!;

    private static readonly MethodInfo StringEndsWith =
        typeof(string).GetMethod(nameof(string.EndsWith), [typeof(string)])!;

    private static readonly MethodInfo EnumerableAnyString = typeof(Enumerable)
        .GetMethods()
        .First(m => m.Name == nameof(Enumerable.Any) && m.GetParameters().Length == 2)
        .MakeGenericMethod(typeof(string));

    // Null when the tree contains no rules (match everything).
    public Expression<Func<TrackIndexEntity, bool>>? Translate(RuleGroup root, QuerySources sources, DateTime nowUtc)
    {
        var row = Expression.Parameter(typeof(TrackIndexEntity), "i");
        var body = BuildNode(root, row, sources, nowUtc);
        return body is null ? null : Expression.Lambda<Func<TrackIndexEntity, bool>>(body, row);
    }

    private Expression? BuildNode(QueryNode node, ParameterExpression row, QuerySources sources, DateTime nowUtc)
    {
        return node switch
        {
            Rule rule => BuildRule(rule, row, sources, nowUtc),
            RuleGroup group => BuildGroup(group, row, sources, nowUtc),
            _ => null
        };
    }

    private Expression? BuildGroup(RuleGroup group, ParameterExpression row, QuerySources sources, DateTime nowUtc)
    {
        Expression? combined = null;
        foreach (var child in group.Children)
        {
            var childExpression = BuildNode(child, row, sources, nowUtc);
            if (childExpression is null)
            {
                continue;
            }

            combined = combined is null
                ? childExpression
                : group.Operator == LogicalOperator.And
                    ? Expression.AndAlso(combined, childExpression)
                    : Expression.OrElse(combined, childExpression);
        }

        return combined;
    }

    private Expression BuildRule(Rule rule, ParameterExpression row, QuerySources sources, DateTime nowUtc)
    {
        if (rule.Property == TrackProperty.Genre)
        {
            return BuildGenre(rule, row, sources.Genres);
        }

        return catalog.Get(rule.Property).DataType switch
        {
            PropertyDataType.String => BuildString(StringMember(rule.Property, row), rule.Operator, Text(rule.Value)),
            PropertyDataType.Numeric => BuildNumeric(rule, row, sources),
            PropertyDataType.Date => BuildDate(rule, row, sources, nowUtc),
            _ => Expression.Constant(true)
        };
    }

    // -- String ------------------------------------------------------------------------------------

    private static MemberExpression StringMember(TrackProperty property, ParameterExpression row)
    {
        return Expression.Property(row, property switch
        {
            TrackProperty.TrackName => nameof(TrackIndexEntity.Name),
            TrackProperty.AlbumName => nameof(TrackIndexEntity.AlbumName),
            TrackProperty.ArtistName => nameof(TrackIndexEntity.ArtistName),
            _ => nameof(TrackIndexEntity.Name)
        });
    }

    private static Expression BuildString(Expression member, FilterOperator op, string value)
    {
        var positive = BuildStringPositive(member, op, value);
        return IsNegative(op) ? Expression.Not(positive) : positive;
    }

    // The affirmative form of a string test (treating DoesNotContain as Contains and NotEquals as Equals);
    // the caller negates when the operator is negative. Lower-cases both sides for case-insensitive matching.
    private static Expression BuildStringPositive(Expression member, FilterOperator op, string value)
    {
        var lowered = Expression.Call(member, StringToLower);
        var constant = Expression.Constant(value.ToLowerInvariant(), typeof(string));
        return op switch
        {
            FilterOperator.Contains or FilterOperator.DoesNotContain => Expression.Call(lowered, StringContains,
                constant),
            FilterOperator.StartsWith => Expression.Call(lowered, StringStartsWith, constant),
            FilterOperator.EndsWith => Expression.Call(lowered, StringEndsWith, constant),
            FilterOperator.Equals or FilterOperator.NotEquals => Expression.Equal(lowered, constant),
            _ => Expression.Constant(true)
        };
    }

    private static bool IsNegative(FilterOperator op)
    {
        return op is FilterOperator.DoesNotContain or FilterOperator.NotEquals;
    }

    // "Genre <op> X" means "the track has a genre matching X" (negated for DoesNotContain/NotEquals → no
    // genre matches). Compiles to an EXISTS over the genre table correlated on (SourceId, TrackId).
    private static Expression BuildGenre(Rule rule, ParameterExpression row, IQueryable<TrackGenreEntity> genres)
    {
        Expression<Func<TrackIndexEntity, IEnumerable<string>>> genreNames =
            i => genres.Where(g => g.SourceId == i.SourceId && g.TrackId == i.TrackId).Select(g => g.Genre);
        var names = Rebind(genreNames, row);

        var genre = Expression.Parameter(typeof(string), "genre");
        var match = BuildStringPositive(genre, rule.Operator, Text(rule.Value));
        var predicate = Expression.Lambda<Func<string, bool>>(match, genre);

        var any = Expression.Call(EnumerableAnyString, names, predicate);
        return IsNegative(rule.Operator) ? Expression.Not(any) : any;
    }

    // -- Numeric -----------------------------------------------------------------------------------

    private static Expression BuildNumeric(Rule rule, ParameterExpression row, QuerySources sources)
    {
        var number = Number(rule.Value);
        return rule.Property switch
        {
            TrackProperty.Rating => Compare(RatingValue(row, sources), Expression.Constant((int)number), rule.Operator),
            TrackProperty.PlayCount => Compare(
                PlayCountValue(row, sources), Expression.Constant((int)number), rule.Operator),
            TrackProperty.Duration => Compare(
                Expression.Property(row, nameof(TrackIndexEntity.DurationTicks)),
                Expression.Constant((long)(number * TimeSpan.TicksPerSecond)), rule.Operator),
            _ => Expression.Constant(true)
        };
    }

    private static Expression Compare(Expression member, Expression constant, FilterOperator op)
    {
        return op switch
        {
            FilterOperator.Equals => Expression.Equal(member, constant),
            FilterOperator.NotEquals => Expression.NotEqual(member, constant),
            FilterOperator.GreaterThan => Expression.GreaterThan(member, constant),
            FilterOperator.GreaterThanOrEqual => Expression.GreaterThanOrEqual(member, constant),
            FilterOperator.LessThan => Expression.LessThan(member, constant),
            FilterOperator.LessThanOrEqual => Expression.LessThanOrEqual(member, constant),
            _ => Expression.Constant(true)
        };
    }

    // -- Date --------------------------------------------------------------------------------------

    private static Expression BuildDate(Rule rule, ParameterExpression row, QuerySources sources, DateTime nowUtc)
    {
        var threshold = ResolveDate(rule.Value, nowUtc);

        if (rule.Property == TrackProperty.LastPlayed)
        {
            var member = LastPlayedValue(row, sources); // DateTime?
            var constant = Expression.Constant(threshold, typeof(DateTime?));
            var isNull = Expression.Equal(member, Expression.Constant(null, typeof(DateTime?)));
            var notNull = Expression.NotEqual(member, Expression.Constant(null, typeof(DateTime?)));

            return rule.Operator switch
            {
                FilterOperator.Before => Expression.LessThan(member, constant),
                FilterOperator.After => Expression.GreaterThan(member, constant),
                FilterOperator.WithinLast => Expression.AndAlso(notNull,
                    Expression.GreaterThanOrEqual(member, constant)),
                // Not within the window also matches never-played (null last-played).
                FilterOperator.NotWithinLast => Expression.OrElse(isNull, Expression.LessThan(member, constant)),
                _ => Expression.Constant(true)
            };
        }

        var added = Expression.Property(row, nameof(TrackIndexEntity.DateAddedUtc));
        var addedConstant = Expression.Constant(threshold, typeof(DateTime));
        return rule.Operator switch
        {
            FilterOperator.Before => Expression.LessThan(added, addedConstant),
            FilterOperator.After => Expression.GreaterThan(added, addedConstant),
            FilterOperator.WithinLast => Expression.GreaterThanOrEqual(added, addedConstant),
            FilterOperator.NotWithinLast => Expression.LessThan(added, addedConstant),
            _ => Expression.Constant(true)
        };
    }

    private static DateTime ResolveDate(QueryValue value, DateTime nowUtc)
    {
        return value switch
        {
            AbsoluteDateValue absolute => absolute.DateUtc,
            RelativeDateValue relative => relative.Unit switch
            {
                DateUnit.Days => nowUtc.AddDays(-relative.Amount),
                DateUnit.Weeks => nowUtc.AddDays(-7 * relative.Amount),
                DateUnit.Months => nowUtc.AddMonths(-relative.Amount),
                DateUnit.Years => nowUtc.AddYears(-relative.Amount),
                _ => nowUtc
            },
            _ => nowUtc
        };
    }

    // -- Correlated facet values -------------------------------------------------------------------

    private static Expression RatingValue(ParameterExpression row, QuerySources sources)
    {
        var ratings = sources.Ratings;
        Expression<Func<TrackIndexEntity, int>> selector = i => ratings
            .Where(r => r.SourceId == i.SourceId && r.TrackId == i.TrackId)
            .Select(r => (int?)r.Rating)
            .FirstOrDefault() ?? 0;
        return Rebind(selector, row);
    }

    private static Expression PlayCountValue(ParameterExpression row, QuerySources sources)
    {
        var plays = sources.Plays;
        Expression<Func<TrackIndexEntity, int>> selector = i => plays
            .Where(p => p.SourceId == i.SourceId && p.TrackId == i.TrackId)
            .Select(p => (int?)p.PlayCount)
            .FirstOrDefault() ?? 0;
        return Rebind(selector, row);
    }

    private static Expression LastPlayedValue(ParameterExpression row, QuerySources sources)
    {
        var plays = sources.Plays;
        Expression<Func<TrackIndexEntity, DateTime?>> selector = i => plays
            .Where(p => p.SourceId == i.SourceId && p.TrackId == i.TrackId)
            .Select(p => (DateTime?)p.LastPlayedUtc)
            .FirstOrDefault();
        return Rebind(selector, row);
    }

    private static Expression Rebind<T>(Expression<Func<TrackIndexEntity, T>> lambda, ParameterExpression row)
    {
        return new ParameterReplacer(lambda.Parameters[0], row).Visit(lambda.Body);
    }

    private static string Text(QueryValue value)
    {
        return value is TextValue text ? text.Text : string.Empty;
    }

    private static double Number(QueryValue value)
    {
        return value is NumberValue number ? number.Number : 0;
    }

    private sealed class ParameterReplacer(ParameterExpression from, Expression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node)
        {
            return node == from ? to : base.VisitParameter(node);
        }
    }
}