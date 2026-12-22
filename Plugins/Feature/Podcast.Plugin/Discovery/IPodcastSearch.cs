// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Podcast.Plugin.Discovery;

internal interface IPodcastSearch
{
    Task<IReadOnlyList<PodcastSearchResult>> SearchAsync(string term, CancellationToken cancellationToken = default);
}