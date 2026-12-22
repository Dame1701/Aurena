// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace AudioTransformation.Plugin.Encoding.Formats.Flac;

internal class FlacProfileSettings
{
    /// <summary>Compression level 0–8. 0 = fastest/largest, 8 = slowest/smallest.</summary>
    public int CompressionLevel { get; set; } = 5;

    /// <summary>Use mid-side stereo coding (more efficient for correlated stereo signals).</summary>
    public bool MidSideStereo { get; set; } = true;

    /// <summary>Adaptively switch between mid-side and left-right stereo coding.</summary>
    public bool LooseMidSideStereo { get; set; } = false;

    /// <summary>Restrict to the FLAC streamable subset for maximum compatibility.</summary>
    public bool StreamableSubset { get; set; } = true;
}