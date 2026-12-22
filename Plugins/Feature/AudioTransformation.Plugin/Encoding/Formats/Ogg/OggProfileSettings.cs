// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace AudioTransformation.Plugin.Encoding.Formats.Ogg;

internal enum OggMode
{
    Quality,
    Bitrate
}

internal class OggProfileSettings
{
    public OggMode Mode { get; set; } = OggMode.Quality;

    /// <summary>Vorbis quality 0–10 (maps to vorbisenc quality 0.0–1.0).</summary>
    public int Quality { get; set; } = 6;

    /// <summary>Target bitrate in kbps (used in Bitrate mode).</summary>
    public int TargetBitrate { get; set; } = 192;

    /// <summary>Minimum bitrate in kbps. 0 = auto.</summary>
    public int MinBitrate { get; set; } = 0;

    /// <summary>Maximum bitrate in kbps. 0 = auto.</summary>
    public int MaxBitrate { get; set; } = 0;
}