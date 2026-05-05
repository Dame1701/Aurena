// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Ripper.Plugin.Models;

public class DiscTrack
{
    public int Number { get; init; }
    public string Title { get; set; } = string.Empty;
    public string Artist { get; set; } = string.Empty;
    public string AlbumArtist { get; set; } = string.Empty;
    public TimeSpan Duration { get; init; }
    public int LbaOffset { get; init; } // Raw LBA from ioctl
}