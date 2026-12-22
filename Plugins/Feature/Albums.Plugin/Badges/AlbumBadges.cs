// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Extensibility;

namespace Albums.Plugin.Badges;

// The one place the Albums plugin mints its MediaBadges, so the badge a track row shows, the badge a search
// result carries and the badge the catalogue registers are all built the same way — a filter key can never
// drift between them.
internal static class AlbumBadges
{
    // The collection-kind badge for an album-level hit — an album has no single file format of its own.
    internal static readonly MediaBadge AlbumKind =
        new()
        {
            Key = "album",
            Label = "Album",
            Category = BadgeCategory.Kind
        };

    // The file-format badge for a track, from its path (e.g. "…/track.flac" → FLAC).
    internal static MediaBadge FileFormat(string filePath)
        => FromExtension(Path.GetExtension(filePath).TrimStart('.'));

    // The file-format badge for a bare extension (no dot), the form the supported-extensions set carries.
    internal static MediaBadge FromExtension(string extension)
        => new()
        {
            Key = extension.ToLowerInvariant(),
            Label = extension.ToUpperInvariant(),
            Category = BadgeCategory.FileFormat
        };
}