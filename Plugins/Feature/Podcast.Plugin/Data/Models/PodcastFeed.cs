// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;

namespace Podcast.Plugin.Data.Models;

internal sealed class PodcastFeed : TrackCollection, IAttributedCollection, IArtworkCollection
{
    public string FeedUrl { get; set; } = string.Empty;

    // The media pool this feed's episodes download into ({pool}/Podcasts/{feedId}).
    // Null only for feeds created before a pool was assigned; new subscriptions always stamp it.
    public MediaPoolId? DownloadPoolId { get; set; }

    public string? Description { get; set; }

    public string? ImageUrl { get; set; }

    public string? Category { get; set; }

    public DateTime? LastChecked { get; set; }

    public DateTimeOffset? LastBuildDate { get; set; }

    public List<PodcastEpisode> Episodes { get; init; } = [];

    public override List<ITrack> OrderedTracks => Episodes.OrderBy(e => e.Index).Cast<ITrack>().ToList();

    public override string SourcePluginName => "Podcasts";

    public string? ArtworkPath { get; set; }

    // Artist (the iTunes feed author) and ArtworkPath (the feed cover) used to be inherited from the
    // TrackCollection base; they are declared here now that the base carries only the universal members.
    // Both are persisted columns on Pod_Feed.
    public string Artist { get; set; } = string.Empty;
}