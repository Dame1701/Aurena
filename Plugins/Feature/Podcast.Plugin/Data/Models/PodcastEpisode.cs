// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Aurena.Core.TypedIds;

namespace Podcast.Plugin.Data.Models;

internal sealed class PodcastEpisode : ITrack
{

    // The canonical podcast source id (stable constant Guid) — the single definition the source and any
    // consumers share.
    public static readonly SourceId Source = (SourceId)new Guid("92efd5a5-9473-4ab6-824b-5f0ec16bed3b");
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

    // The publisher's own episode number, from <itunes:episode>. Null when the feed omits the tag
    // (most do) or fills it with something non-numeric — unlike Index, which is only this episode's
    // position in the feed and shifts every time a newer one is published.
    public int? EpisodeNumber { get; set; }

    // The season from <itunes:season>. Null for the great majority of shows, which run unseasoned.
    // Where it is set, EpisodeNumber restarts at 1 each season, so the two only identify an episode
    // together — a season-numbered show has as many episode 1s as it has seasons.
    public int? SeasonNumber { get; set; }

    public TimeSpan Duration { get; set; }

    public SourceId SourceId => Source;

    public int DiscNumber => 0;

    public string FilePath => LocalPath is { Length: > 0 } ? LocalPath : EnclosureUrl;

    public int SubsongIndex => 0;
}