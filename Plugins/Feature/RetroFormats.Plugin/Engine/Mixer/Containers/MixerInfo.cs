// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
//  Based on NostalgicPlayer source (NostalgicPlayer license applies).
// --------------------------------------------------------------

using Polycode.NostalgicPlayer.Kit.Containers;

namespace RetroFormats.Plugin.Engine.Mixer.Containers;

internal class MixerInfo : PlayerMixerInfo
{
    public bool SwapSpeakers { get; set; }
    public bool EmulateFilter { get; set; }
    public bool EnableEqualiser { get; set; }
    public bool DisableCenterSpeaker { get; init; }
}