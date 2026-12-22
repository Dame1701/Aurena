// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Albums.Plugin.Artwork.Sources;

// Names are spelt "Simon & Garfunkel" in one catalogue and "Simon and Garfunkel" in another; these rules treat
// the two as the same name when searching and when judging a vendor's answer.
internal static class CoverArtNames
{
    public static IReadOnlyList<string> Variants(string name)
    {
        var alternate = SwapAmpersand(name);
        return string.Equals(name, alternate, StringComparison.OrdinalIgnoreCase)
            ? [name]
            : [name, alternate];
    }

    public static bool Match(string? a, string b)
        => a is not null &&
           (string.Equals(a, b, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(SwapAmpersand(a), b, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(a, SwapAmpersand(b), StringComparison.OrdinalIgnoreCase));

    private static string SwapAmpersand(string s)
        => s.Contains(" & ")
            ? s.Replace(" & ", " and ")
            : s.Replace(" and ", " & ", StringComparison.OrdinalIgnoreCase);
}
