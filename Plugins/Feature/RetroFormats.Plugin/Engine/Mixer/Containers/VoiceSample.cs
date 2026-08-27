// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
namespace RetroFormats.Plugin.Engine.Mixer.Containers;

internal class VoiceSample
{
    public Array? SampleData { get; set; }
    public uint Start { get; set; }
    public uint Length { get; set; }
}