// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Globalization;
using System.Text.RegularExpressions;

namespace Podcast.Plugin.Episodes;

// Reads the episode number a publisher writes into the episode's title.
//
// <itunes:episode> is the field built for this, but publishers use it inconsistently: Beef And Dairy
// numbers every item in its feed with it (bonus shows included), so its tag runs 9 ahead of the number in
// its own titles, while Retro Asylum numbers all 241 titles and tags only 19 of them. The title is what
// the listener actually reads, so it wins where a feed uses it.
//
// The number must LEAD the title. "Jumanji CWS - Episode 1007" is a bonus item that merely mentions an
// episode, and returning 1007 for it would be worse than returning nothing.
//
// Decimal, because shows slot interstitials between episodes as "Ep 97.5". Truncating those to 97 puts two
// different episodes under the same number in the same list.
internal static partial class EpisodeTitleNumber
{
    public static decimal? Parse(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        var match = LeadingNumber().Match(title.Trim());

        // Invariant, not current culture: the number is transcribed from the publisher's title, so "97.5"
        // stays "97.5" rather than becoming "97,5" for a reader in a comma-decimal locale.
        return match.Success
               && decimal.TryParse(match.Groups["n"].ValueSpan, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;
    }

    // "Episode 137 - …", "Ep. 12 …", "#143 …", or a bare "143. / 143: / 143 - …". The bare form requires a
    // separator after the digits so a title opening with a year ("2025 was a big year") isn't read as one.
    // The optional ".5" needs a digit straight after the point, so "143. The One" still reads as 143 with
    // the point serving as its separator.
    [GeneratedRegex(
        @"^(?:(?:episode|ep\.?)\s*|\#)(?<n>\d{1,5}(?:\.\d{1,2})?)\b|^(?<n>\d{1,5}(?:\.\d{1,2})?)\s*[.:\-–—]",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LeadingNumber();
}
