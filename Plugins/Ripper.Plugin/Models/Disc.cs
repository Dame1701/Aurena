// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Ripper.Plugin.Models;

public class Disc
{
    public string        Title              { get; set; } = "Unknown Album";
    public string        Artist             { get; set; } = "Unknown Artist";
    public int           Year              { get; set; }
    public string        MusicBrainzReleaseId { get; set; } = string.Empty;
    public List<DiscTrack> Tracks           { get; init; } = [];
}
