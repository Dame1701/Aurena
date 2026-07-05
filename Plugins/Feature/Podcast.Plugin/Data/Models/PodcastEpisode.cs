// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Abstractions;
using Aurena.Core.TypedIds;

namespace Podcast.Plugin.Data.Models;

internal sealed class PodcastEpisode : ITrack
{
    public Guid FeedId { get; set; }

    // This is not actually a Guid, it's a string which comes from the RSS spec
    public string EpisodeGuid { get; set; } = string.Empty;

    public string EnclosureUrl { get; set; } = string.Empty;

    public string? LocalPath { get; set; }

    public DateTimeOffset PublishedAt { get; set; }

    public string? Description { get; set; }
    public TrackId Id { get; init; } = TrackId.Generate();

    public string Name { get; set; } = "Unknown";

    public int Index { get; set; }

    public TimeSpan Duration { get; set; }

    // The canonical podcast source id (stable constant Guid) — the single definition the source and any
    // consumers share.
    public static readonly SourceId Source = (SourceId)new Guid("92efd5a5-9473-4ab6-824b-5f0ec16bed3b");

    public SourceId SourceId => Source;

    public int DiscNumber => 0;

    public string FilePath => LocalPath is { Length: > 0 } ? LocalPath : EnclosureUrl;

    public int SubsongIndex => 0;
}