// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Equaliser;

/// <summary>
///     Turns the messy, inconsistent genre tags found in real libraries into clean lowercase tokens
///     ready for keyword matching — without touching the stored data. Lowercases, splits compound tags
///     ("Electronica/Dance", "Rap &amp; Hip-Hop") into their parts, collapses separators, and drops
///     non-musical bucket tags ("Other", "Soundtrack").
/// </summary>
public static class GenreNormaliser
{
    private static readonly char[] Separators = ['/', ',', '&'];

    // Bucket/placeholder tags that map to no curve — dropped so they don't count as unmatched genres.
    private static readonly HashSet<string> Junk = new(StringComparer.Ordinal)
    {
        "other",
        "general",
        "genre",
        "misc",
        "game",
        "comedy",
        "musical",
        "soundtrack",
        "soundtracks"
    };

    // Genres whose names legitimately contain a separator and must not be split apart.
    private static readonly HashSet<string> DoNotSplit = new(StringComparer.Ordinal)
    {
        "r&b",
        "drum & bass"
    };

    /// <summary>The distinct normalised tokens, in first-seen order.</summary>
    public static IReadOnlyList<string> Normalise(IEnumerable<string> rawGenres)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var raw in rawGenres)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            var lower = raw.Trim().ToLowerInvariant();

            var parts = DoNotSplit.Contains(Collapse(lower))
                ? [lower]
                : lower.Split(Separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            foreach (var part in parts)
            {
                var token = Collapse(part);
                if (token.Length == 0 || Junk.Contains(token))
                {
                    continue;
                }

                if (seen.Add(token))
                {
                    result.Add(token);
                }
            }
        }

        return result;
    }

    // Replace '-'/'_' with spaces and squeeze runs of whitespace, so "hip-hop" and "hip  hop" both
    // become "hip hop". Leaves '&' intact (it carries meaning in "r&b").
    private static string Collapse(string value)
    {
        var chars = new char[value.Length];
        var length = 0;
        var lastWasSpace = false;

        foreach (var c in value)
        {
            var ch = c is '-' or '_' ? ' ' : c;
            if (ch == ' ')
            {
                if (lastWasSpace || length == 0)
                {
                    continue;
                }

                lastWasSpace = true;
            }
            else
            {
                lastWasSpace = false;
            }

            chars[length++] = ch;
        }

        if (length > 0 && chars[length - 1] == ' ')
        {
            length--;
        }

        return new string(chars, 0, length);
    }
}