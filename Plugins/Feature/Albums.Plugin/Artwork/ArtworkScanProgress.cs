// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Albums.Plugin.Artwork;

internal record ArtworkScanProgress(int Current, int Total, string Artist, string AlbumName);