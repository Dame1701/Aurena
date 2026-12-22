// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Globalization;

namespace Aurena.UI.Common;

/// <summary>
///     Sample rates as a listener says them: 44.1, 48, 96 — never 44,100.
///     <para>
///         Returns the number alone rather than a finished phrase, because the unit is spaced differently
///         depending on where it lands: tight against the figure in the transport's shorthand ("44.1kHz"),
///         spaced in the settings prose ("44.1 kHz"). One place decides what the number looks like; each
///         caller decides how it sits.
///     </para>
/// </summary>
internal static class SampleRateText
{
    /// <summary>
    ///     What a readout shows when there is nothing to state yet. An em dash rather than a sentence:
    ///     these sit in a column of values, and "Nothing playing" reads as an answer where a dash reads as
    ///     the absence of one — which is what it is.
    /// </summary>
    internal const string NothingPlaying = "—";

    /// <summary>44100 → "44.1", 48000 → "48", 176400 → "176.4". Trailing zeros are noise at any size.</summary>
    internal static string Kilohertz(int sampleRate)
        => (sampleRate / 1000.0).ToString("0.###", CultureInfo.InvariantCulture);
}
