// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace AudioTransformation.Plugin.CdRipper;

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