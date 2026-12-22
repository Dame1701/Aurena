// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace AudioTransformation.Plugin.Encoding.Formats.Aac;

internal enum AacRateControl
{
    CBR,
    VBR
}

internal class AacProfileSettings
{
    public AacRateControl RateControl { get; set; } = AacRateControl.CBR;

    /// <summary>CBR target bitrate in kbps.</summary>
    public int Bitrate { get; set; } = 256;

    /// <summary>fdkaacenc VBR quality preset 1–5 (1 = lowest, 5 = highest).</summary>
    public int VbrPreset { get; set; } = 4;

    /// <summary>fdkaacenc VBR peak bitrate in kbps. 0 = no limit.</summary>
    public int PeakBitrate { get; set; } = 0;
}