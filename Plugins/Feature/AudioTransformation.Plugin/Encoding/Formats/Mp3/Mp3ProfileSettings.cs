// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace AudioTransformation.Plugin.Encoding.Formats.Mp3;

internal enum Mp3Mode
{
    CBR,
    VBR,
    ABR
}

internal enum Mp3EncodingEngineQuality
{
    Fast,
    Standard,
    Best
}

internal class Mp3ProfileSettings
{
    public Mp3Mode Mode { get; set; } = Mp3Mode.CBR;
    public int CbrBitrate { get; set; } = 320;

    /// <summary>VBR quality level 0–9, where 0 = best quality / largest file.</summary>
    public int VbrQuality { get; set; } = 2;

    /// <summary>ABR target bitrate in kbps.</summary>
    public int AbrMeanBitrate { get; set; } = 192;

    public Mp3EncodingEngineQuality EngineQuality { get; set; } = Mp3EncodingEngineQuality.Standard;
    public bool Mono { get; set; } = false;
}