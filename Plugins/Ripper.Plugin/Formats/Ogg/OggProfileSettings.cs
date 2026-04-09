// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Ripper.Plugin.Formats.Ogg;

public class OggProfileSettings
{
    /// <summary>Vorbis quality, 0–10 (maps to vorbisenc quality 0.0–1.0).</summary>
    public int Quality { get; set; } = 6;
}
