// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Abstractions;
using Audora.Core.Models;
using Audora.Core.TypedIds;
using MessagePack;

namespace Podcast.Plugin.Models;

[MessagePackObject(true)]
public sealed class PodcastFeed : TrackCollection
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

    [IgnoreMember] public List<PodcastEpisode> Episodes { get; init; } = [];

    public override List<ITrack> OrderedTracks => Episodes.OrderBy(e => e.Index).Cast<ITrack>().ToList();

    public override string SourcePluginName => "Podcasts";
}
