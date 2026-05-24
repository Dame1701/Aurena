// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Abstractions;
using Audora.Core.TypedIds;

namespace Podcast.Plugin.Models;

public sealed class PodcastEpisode : ITrack
{
    public PodcastEpisode(string filePath)
    {
        Id = TrackId.Generate();
        FilePath = filePath;
    }

    public TrackId Id { get; init; }
    public string SourceId => "podcast";
    public string Name { get; set; } = "Unknown";
    public int Index { get; set; }
    public int DiscNumber { get; set; }
    public TimeSpan Duration { get; set; }
    public string FilePath { get; set; }
    public int SubsongIndex => 0;
}