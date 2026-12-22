// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Albums.Plugin.Metadata;

// Release dates arrive as "1975", "1975-11" or "1975-11-21"; the year is always the first four characters.
internal static class ReleaseDate
{
    // The year, or 0 when the date is missing or does not start with four digits.
    public static uint YearOf(string? date)
        => date is { Length: >= 4 } && uint.TryParse(date[..4], out var year) ? year : 0;
}
