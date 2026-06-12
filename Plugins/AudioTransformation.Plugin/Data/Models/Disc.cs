// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace AudioTransformation.Plugin.Data.Models;

internal class Disc
{
    public string Title { get; set; } = "Unknown Album";
    public string Artist { get; set; } = "Unknown Artist";
    public int Year { get; set; }
    public int DiscNumber { get; set; } = 1;
    public string MusicBrainzReleaseId { get; set; } = string.Empty;
    public string? MetadataError { get; set; }
    public List<DiscTrack> Tracks { get; init; } = [];
}