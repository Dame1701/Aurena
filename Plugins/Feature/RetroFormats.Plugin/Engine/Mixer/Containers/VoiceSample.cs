// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
//  Based on NostalgicPlayer source (NostalgicPlayer license applies).
// --------------------------------------------------------------

namespace RetroFormats.Plugin.Engine.Mixer.Containers;

internal class VoiceSample
{
    public Array? SampleData { get; set; }
    public uint Start { get; set; }
    public uint Length { get; set; }
}