// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
namespace RetroFormats.Plugin.Engine.Mixer.Containers;

internal class VoiceSampleInfo
{
    public SampleFlag Flags { get; set; }
    public VoiceSample Sample { get; } = new();
    public VoiceSample? Loop { get; set; }
}