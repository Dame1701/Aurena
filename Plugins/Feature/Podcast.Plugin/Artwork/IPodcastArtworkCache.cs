// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Podcast.Plugin.Artwork;

internal interface IPodcastArtworkCache
{
    Task<string?> GetLocalPathAsync(string? imageUrl, CancellationToken cancellationToken = default);
}