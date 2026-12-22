// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace AudioTransformation.Plugin.Encoding.Formats.Aiff;

internal class AiffProfileSettings
{
    /// <summary>
    ///     16 or 24. AIFF stores samples uncompressed, so this is the only setting it has — there is no
    ///     quality/size tradeoff to make, just how wide each sample is written.
    /// </summary>
    public int BitsPerSample { get; set; } = 16;
}
