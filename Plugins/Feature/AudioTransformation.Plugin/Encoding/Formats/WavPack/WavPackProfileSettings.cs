// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace AudioTransformation.Plugin.Encoding.Formats.WavPack;

/// <summary>Speed against compression, the only tradeoff a lossless encoder has.</summary>
internal enum WavPackCompressionMode
{
    Fast,
    Normal,
    High,
    VeryHigh
}

internal class WavPackProfileSettings
{
    public WavPackCompressionMode Mode { get; set; } = WavPackCompressionMode.Normal;

    /// <summary>
    ///     Extra filter passes, 0–6. Slower for a little more compression; 0 is the element's own default.
    ///     Lossless either way — this buys size, never quality.
    /// </summary>
    public int ExtraProcessing { get; set; } = 0;
}
