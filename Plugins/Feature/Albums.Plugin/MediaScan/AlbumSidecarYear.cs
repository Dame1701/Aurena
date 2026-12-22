// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;

namespace Albums.Plugin.MediaScan;

/// <summary>
///     The one rule for the year an album sidecar stands for: the original release date when it has one,
///     else the release date, taking the leading four digits. The scan and the sidecar-to-tag writer both
///     use it, so the Year tag written to a file and the year stored for the album cannot drift apart.
/// </summary>
internal static class AlbumSidecarYear
{
    /// <summary>The year, or 0 when the sidecar carries no parseable date.</summary>
    public static uint Of(AlbumSidecar? sidecar)
    {
        var date = !string.IsNullOrEmpty(sidecar?.OriginalReleaseDate)
            ? sidecar.OriginalReleaseDate
            : sidecar?.ReleaseDate;

        return ReleaseDate.YearOf(date);
    }
}
