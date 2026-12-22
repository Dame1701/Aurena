// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace AudioTransformation.Plugin.Encoding.Formats.Opus;

/// <summary>How opusenc spends the bitrate it is given.</summary>
internal enum OpusBitrateMode
{
    /// <summary>Varies the rate but holds it near the target — the default, and what a file wants.</summary>
    ConstrainedVbr,

    /// <summary>Unconstrained: spends what each passage needs, so the target is an average, not a ceiling.</summary>
    Vbr,

    /// <summary>A fixed rate, for a transport that needs a predictable one. Wastes bits on easy passages.</summary>
    Cbr
}

internal class OpusProfileSettings
{
    /// <summary>Target bitrate in kbps. Opus is transparent for most music well below where AAC is.</summary>
    public int Bitrate { get; set; } = 128;

    public OpusBitrateMode BitrateMode { get; set; } = OpusBitrateMode.ConstrainedVbr;

    /// <summary>Encoder effort 0–10. 10 costs CPU at encode time only and is the element's own default.</summary>
    public int Complexity { get; set; } = 10;
}
