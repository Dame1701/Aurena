// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace RetroFormats.Plugin.Engine.Mixer.Containers;

internal class VoiceSample
{
    public Array? SampleData { get; set; }
    public uint Start { get; set; }
    public uint Length { get; set; }
}