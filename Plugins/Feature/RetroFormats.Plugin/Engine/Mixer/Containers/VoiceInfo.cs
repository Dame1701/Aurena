// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
//  Based on NostalgicPlayer source (NostalgicPlayer license applies).
// --------------------------------------------------------------

using Polycode.NostalgicPlayer.Kit.Interfaces;

namespace RetroFormats.Plugin.Engine.Mixer.Containers;

internal class VoiceInfo
{
    public bool Enabled { get; set; }
    public bool Kick { get; set; }
    public bool Active { get; set; }
    public VoiceFlag Flags { get; set; }
    public VoiceSampleInfo SampleInfo { get; set; } = null!;
    public VoiceSampleInfo? NewSampleInfo { get; set; }
    public int NewPosition { get; set; }
    public bool RelativePosition { get; set; }
    public uint Frequency { get; set; }
    public int Volume { get; set; }
    public int Panning { get; set; }
    public int RampVolume { get; set; }
    public int[] PanningVolume { get; set; } = null!;
    public int[] OldPanningVolume { get; set; } = null!;
    public long Current { get; set; }
    public long Increment { get; set; }
    public IChannel.InterruptHandler? Interrupt { get; set; }
}