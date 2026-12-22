// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Podcast.Plugin.Discovery;

internal interface IPodcastDirectory
{
    string Name { get; }

    int Priority { get; }

    bool IsConfigured { get; }

    Task<IReadOnlyList<PodcastSearchResult>> SearchAsync(string term, CancellationToken cancellationToken = default);
}