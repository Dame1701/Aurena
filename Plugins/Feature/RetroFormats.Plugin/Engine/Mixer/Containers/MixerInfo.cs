// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Polycode.NostalgicPlayer.Kit.Containers;

namespace RetroFormats.Plugin.Engine.Mixer.Containers;

internal class MixerInfo : PlayerMixerInfo
{
    public bool SwapSpeakers { get; set; }
    public bool EmulateFilter { get; set; }
    public bool EnableEqualiser { get; set; }
    public bool DisableCenterSpeaker { get; init; }
}