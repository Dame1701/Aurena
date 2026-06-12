// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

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

    /// <summary>Minimum bitrate clamp in kbps (VBR/ABR). 0 = no limit.</summary>
    public int VbrMinBitrate { get; set; } = 0;

    /// <summary>Maximum bitrate clamp in kbps (VBR/ABR). 0 = no limit.</summary>
    public int VbrMaxBitrate { get; set; } = 0;

    public Mp3EncodingEngineQuality EngineQuality { get; set; } = Mp3EncodingEngineQuality.Standard;
    public bool Mono { get; set; } = false;
}