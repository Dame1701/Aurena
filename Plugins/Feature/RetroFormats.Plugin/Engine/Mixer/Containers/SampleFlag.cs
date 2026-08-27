// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
namespace RetroFormats.Plugin.Engine.Mixer.Containers;

[Flags]
internal enum SampleFlag
{
    None = 0,
    _16Bits = 0x0001,
    Stereo = 0x0002,
    Bidi = 0x0200,
    Reverse = 0x0400
}