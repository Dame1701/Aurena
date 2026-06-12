// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace AudioTransformation.Plugin.CdRipper.Settings;

internal enum ParanoiaMode
{
    Full,
    Overlap,
    None
}

internal class CdRipperSettings
{
    public const string SectionName = "AudioTransformation.Plugin:CdRipper";

    public string Device { get; set; } = "/dev/cdrom";

    public ParanoiaMode ParanoiaMode { get; set; } = ParanoiaMode.Full;
}