// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.RegularExpressions;

namespace Aurena.Core;

public static partial class StringExtensions
{
    // Collapses blank (null / empty / whitespace) to null — for optional fields that should carry null
    // rather than a meaningless empty value.
    public static string? NullIfBlank(this string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value;

    // Returns the value unless it is blank (null / empty / whitespace), in which case the fallback wins.
    public static string OrFallback(this string? value, string fallback)
        => string.IsNullOrWhiteSpace(value) ? fallback : value;

    public static string SanatiseName(this string str)
        => str.FilterOutTextInParenthesis().FilterOutTextInSquareParenthesis().Trim();

    public static string StripLeadingArticle(this string value, IReadOnlyList<string> articles)
    {
        var article = articles.FirstOrDefault(x => value.StartsWith(x, StringComparison.CurrentCultureIgnoreCase));
        return article is not null ? value[article.Length..] : value;
    }

    public static string FilterOutTextInSquareParenthesis(this string str)
        => FilterSquareParenthesis().Replace(str, string.Empty);

    public static string FilterOutTextInParenthesis(this string str)
        => FilterParenthesis().Replace(str, string.Empty);

    [GeneratedRegex(@"\s*\(.*?\)")]
    private static partial Regex FilterParenthesis();

    [GeneratedRegex(@"\s*\[.*?\]")]
    private static partial Regex FilterSquareParenthesis();
}