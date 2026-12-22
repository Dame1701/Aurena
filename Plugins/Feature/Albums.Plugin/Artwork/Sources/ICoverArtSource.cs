// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Albums.Plugin.Artwork.Sources;

// One place cover art can come from: a vendor's web service, or the album's own folder. The artwork service
// asks each in turn and keeps the first image it is given, so adding a provider is one new class and a
// registration. A source that cannot help (no usable id, nothing found, the vendor is down) answers null; it
// never throws for those, so one provider failing cannot stop the next being asked.
internal interface ICoverArtSource
{
    Task<byte[]?> FindAsync(CoverArtQuery query, CancellationToken cancellationToken);
}
